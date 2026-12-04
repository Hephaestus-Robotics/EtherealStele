#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")"

if [[ $# -gt 1 || (${1:-} != "" && ${1:-} != "--smoke") ]]; then
    printf 'Usage: bash contracts/anvil.sh [--smoke]\n' >&2
    exit 1
fi

for tool in anvil cast npm node; do
    if ! command -v "$tool" >/dev/null; then
        printf 'Missing %s. Install Node.js and Foundry, and add their binaries to PATH.\n' "$tool" >&2
        exit 1
    fi
done

port=${ANVIL_PORT:-8545}
rpc="http://127.0.0.1:$port"
if cast chain-id --rpc-url "$rpc" --rpc-timeout 1 >/dev/null 2>&1; then
    printf 'An RPC node is already running at %s. Set ANVIL_PORT to a free port.\n' "$rpc" >&2
    exit 1
fi

npm run build
anvil --host 127.0.0.1 --port "$port" --chain-id 31337 --hardfork prague \
    --accounts 2 --balance 10000 --silent &
anvil_pid=$!
trap 'kill "$anvil_pid" 2>/dev/null || true; wait "$anvil_pid" 2>/dev/null || true' EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

for ((attempt = 0; attempt < 50; attempt++)); do
    kill -0 "$anvil_pid"
    if [[ "$(cast chain-id --rpc-url "$rpc" --rpc-timeout 1 2>/dev/null || true)" == "31337" ]]; then
        break
    fi
    sleep 0.1
done
if ((attempt == 50)); then
    printf 'Anvil did not become ready at %s.\n' "$rpc" >&2
    exit 1
fi

read -r admin buyer < <(cast rpc --rpc-url "$rpc" eth_accounts | node -e '
    const accounts = JSON.parse(require("node:fs").readFileSync(0, "utf8"));
    console.log(accounts.slice(0, 2).join(" "));
')

metadata_uri="https://example.invalid/licenses/"
constructor_args=$(cast abi-encode "constructor(string,string,string,address)" \
    "EtherealStele License" "STELE" "$metadata_uri" "$admin")
bytecode=$(< artifacts/EtherealSteleLicense_sol_EtherealSteleLicense.bin)
send=(cast send --rpc-url "$rpc" --unlocked --from "$admin" --json)
contract=$("${send[@]}" --create "0x${bytecode}${constructor_args#0x}" | node -e '
    const receipt = JSON.parse(require("node:fs").readFileSync(0, "utf8"));
    if (!/^0x[0-9a-f]{40}$/i.test(receipt.contractAddress ?? "") || BigInt(receipt.status) !== 1n) {
        throw new Error("Contract deployment failed");
    }
    console.log(receipt.contractAddress);
')

printf 'RPC_URL=%s\nCHAIN_ID=31337\nCONTRACT_ADDRESS=%s\nADMIN_ADDRESS=%s\nBUYER_ADDRESS=%s\n' \
    "$rpc" "$contract" "$admin" "$buyer"

if [[ ${1:-} == "--smoke" ]]; then
    zero_hash=0x$(printf '%064d' 0)
    "${send[@]}" "$contract" "registerProduct(uint256,uint8,bytes32)" 1 0 "$zero_hash" >/dev/null
    "${send[@]}" "$contract" "mint(uint256,address)" 1 "$buyer" >/dev/null
    owner=$(cast call --rpc-url "$rpc" "$contract" "ownerOf(uint256)(address)" 1)
    token_uri=$(cast call --rpc-url "$rpc" "$contract" "tokenURI(uint256)(string)" 1)
    if [[ "$(printf '%s' "$owner" | tr '[:upper:]' '[:lower:]')" != "$buyer" \
        || "${token_uri//\"/}" != "${metadata_uri}1" ]]; then
        printf 'Smoke test failed. Owner: %s, metadata URI: %s\n' "$owner" "$token_uri" >&2
        exit 1
    fi
    printf 'Smoke test passed: registered product 1 and verified token 1 owner and metadata URI.\n'
else
    printf 'Anvil is running locally. Press Ctrl+C to stop it.\n'
    wait "$anvil_pid"
fi
