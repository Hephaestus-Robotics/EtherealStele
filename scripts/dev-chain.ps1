$ErrorActionPreference = "Stop"
$rpc = "http:127.0.0.1:8545"
$mnemonic = "test test test test test test test test test test test junk"

# Compiles the contract with our existing npm pipeline
Push-Location contracts; npm install; npm run build; Pop-Location
$bin = "0x" + (Get-Content contracts/artifacts/EtherealSteleLicense_sol_EtherealSteleLicense.bin -Raw).Trim()

# Starts Anvil (restarts it if an anvil is running)
Get-Process anvil -ErrorAction SilentlyContinue | Stop-Process -Force

# Starts a new anvil in the background
Start-Process anvil -ArgumentList "--chain-id 31337" -WindowStyle Hidden `
    -RedirectStandardOutput anvil.log -RedirectStandardError anvil.err.log

# This checks 30 times if Anvil is up or not
for ($i = 0; $i -lt 30; $i++) {
    try {
        # This is asking Anvil what chain is it, if it answers then we know its up
        # and we can stop this for loop
        Invoke-RestMethod $rpc -Method Post -ContentType "application/json" `
            -Body '{"jsonrpc":"2.0","id":1,"method":"eth_chainId","params":[]}' | Out-Null
        break
    }
    # If no reponse then it tries again
    catch { Start-Sleep -Milliseconds 500 }
}


# Makes 3 test accounts
$accounts = 0..2 | ForEach-Object {
  # Asks for the private key
  $key = (cast wallet private-key --mnemonic $mnemonic --mnemonic-index $_).Trim()
  # Builds a record for the account with the fields index, address, and private key
  [pscustomobject]@{ index = $_; address = (cast wallet address --private-key $key).Trim(); privateKey = $key }
}


# Encodes the contracts constructor values into a hex value
$ctor = (cast abi-encode "constructor(string,string,string,address)" `
         "EtherealStele" "STELE" "http://localhost/token/" $accounts[0].address).Trim()
# Deploys the contract
$r = cast send --rpc-url $rpc --private-key $accounts[0].privateKey --json `
       --create ($bin + $ctor.Substring(2)) | ConvertFrom-Json
if (-not $r.contractAddress) { throw "Deploy failed" }
# Puts the RPC address, chain ID, new contract address, and accounts into a single object 
# then it converts it to JSON and saves it as dev-chain.json
@{ rpc = $rpc; chainId = 31337; contract = $r.contractAddress; accounts = $accounts } |
  ConvertTo-Json -Depth 4 | Set-Content dev-chain.json

# Prints the deployed contract's address
Write-Host "Deployed at $($r.contractAddress)"