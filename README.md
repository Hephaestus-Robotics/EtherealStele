# EtherealStele

EtherealStele is a C# class library that turns Ethereum NFTs into software licenses. Developers self-publish their software (often as a free, open-source download) and sell NFTs that unlock it. A token can be either a **license** (the program checks for it before running) or an **asset** (it unlocks an encrypted content bundle, Roblox-style).

The solution contains four projects:

| Project           | Role                                                                                                          |
| ----------------- | ------------------------------------------------------------------------------------------------------------- |
| **EtherealStele** | The class library: chain access, keys, signing, licensing, device binding, certificates, encrypted assets     |
| **Minter**        | Developer tool: deploy the license contract, define products, mint, render certificates, package assets       |
| **Wallet**        | End-user app on the licensed machine: holds keys and bindings, issues attestations, stores content keys       |
| **Checker**       | Embedded in the licensed software: verifies the license and device binding before running or unlocking assets |

**Guiding rule:** consumer projects never reference Nethereum types. EtherealStele owns all blockchain, key, and crypto details and exposes plain C# interfaces, classes, and records.

---

## Contents

- [Design decisions](#design-decisions)
- [How it works](#how-it-works)
- [Signed message formats](#signed-message-formats)
- [Library API surface](#library-api-surface)
- [Roadmap](#roadmap)
- [Security model](#security-model)
- [Open questions](#open-questions)

---

## Design decisions

### Settled

| Topic                | Decision                                                                                                                                                                    |
| -------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Publishing model     | Developers self-publish. Software may be a free download; the NFT is what's sold. The developer's primary sale is the main path; resales are secondary.                     |
| Storefront           | Each developer runs their own storefront. It mints tokens and delivers content keys.                                                                                        |
| Token standard       | ERC-721. One token = one license or one asset.                                                                                                                              |
| Contract ownership   | Each developer deploys their own license contract (via Minter).                                                                                                             |
| Product kinds        | **License** products (no encryption) and **Asset** products (encrypted content bundle). Set per product.                                                                    |
| Transferability      | Transferable through standard ERC-721 transfers, for compatibility with existing NFT marketplaces.                                                                          |
| Royalties            | ERC-2981 supported. Marketplaces may not honor it, so treat it as a bonus.                                                                                                  |
| Fees                 | Minting fees are acceptable. Products should not be priced below the fees.                                                                                                  |
| Certificate image    | Each token has its own SVG certificate with a unique, license-key-style ID derived from the token. Minter renders it from on-chain data plus a developer-supplied base SVG. |
| Device binding       | Required. Each token is bound to exactly one device. Bindings are per token.                                                                                                |
| Rebinding            | Free, instant, unlimited. Owners can move a token to a new machine at any time.                                                                                             |
| Batch binding        | Many tokens are bound with one owner confirmation using a Merkle root in OpenZeppelin **StandardMerkleTree** format.                                                        |
| Reset on sale        | Automatic: a binding is only valid while its owner equals `ownerOf(tokenId)`.                                                                                               |
| Wallet location      | Wallet runs on the licensed machine and stores bindings, delegation, attestations, and content keys.                                                                        |
| Owner keys           | Local keystore or external hardware wallet (Trezor, Ledger). The owner key only signs delegations and bindings.                                                             |
| Delegate key (key D) | Wallet holds a delegated software key authorized once by the owner. It signs attestations and receives wrapped content keys.                                                |
| Attestations         | Wallet issues short-lived attestations signed by key D. Lifetime: **24 hours**. Renewed on demand. This is also the offline grace period.                                   |
| Content key delivery | The storefront wraps the content key to the buyer's key D at purchase, and re-delivers to any current owner who proves ownership (covers resales and lazy mints).           |
| Key commitments      | The contract stores a hash of each asset product's content key so Wallet can verify a delivered key.                                                                        |

---

## How it works

### Keys

| Key                  | Held by                                 | Signs                        | Used for                                                                           |
| -------------------- | --------------------------------------- | ---------------------------- | ---------------------------------------------------------------------------------- |
| **Owner key**        | Keystore or hardware wallet             | Delegations, binding batches | Proves ownership of the address that owns tokens                                   |
| **Delegate key (D)** | Wallet's encrypted keystore             | Attestations                 | Day-to-day signing without hardware wallet prompts; content keys are wrapped to it |
| **Device key**       | The licensed machine (TPM-backed later) | Device challenges            | Proves Checker is running on the bound machine                                     |
| **Developer key**    | Developer / storefront                  | Mints, lazy-mint vouchers    | Issuing tokens                                                                     |

### Flow: primary purchase

1. The buyer's Wallet sends its signed delegation (key D) to the storefront at checkout.
2. The storefront mints the token (on demand, from a pre-minted pool, or by issuing a lazy-mint voucher the buyer redeems).
3. For asset products, the storefront wraps the content key to key D and returns it. Wallet checks it against the on-chain key hash and stores it.
4. Wallet asks the owner to confirm a binding batch (one confirmation for any number of tokens), then issues a 24-hour attestation.

### Flow: launching licensed software

1. Checker asks Wallet for the token's binding and a current attestation.
2. Checker verifies, in order:
   - The attestation is signed by key D and not expired.
   - The delegation from the owner to key D is valid and not expired.
   - The binding's Merkle proof leads to a root signed by the owner.
   - The owner equals `ownerOf(tokenId)` on-chain.
   - The device in the binding matches this machine (device key signs a fresh challenge).
3. For assets, Wallet unwraps the content key and Checker decrypts the asset container.

### Flow: moving to a new machine (same owner)

1. Install Wallet on the new machine; the owner signs a new delegation for its key D.
2. The owner selects tokens and confirms one binding batch with higher sequence numbers.
3. The old Wallet releases: deletes its key D, bindings, and content keys.
4. If the old machine is gone or uncooperative, its delegation expiry is the backstop.

### Flow: resale (new owner)

1. The token is sold on any marketplace via a standard transfer.
2. All of the seller's bindings for that token stop validating, because `ownerOf` changed.
3. The buyer's Wallet requests the content key from the developer's storefront, proving ownership with its delegation.
4. The buyer binds the token to their device.

---

## Signed message formats

All typed messages use **EIP-712** with an EtherealStele-wide domain:

```
EIP712Domain { name: "EtherealStele", version: "1", chainId }
```

There is no single `verifyingContract` in the domain because one batch can span several developers' contracts; the contract address is included in each message or leaf instead.

### Binding batch (owner-signed)

Leaves use OpenZeppelin **StandardMerkleTree** format:

- Leaf value types: `["uint256 chainId", "address contract", "uint256 tokenId", "address device", "uint64 sequence"]`
- Leaf hash: `keccak256(bytes.concat(keccak256(abi.encode(values))))` (double-hashed)
- Internal nodes: sorted-pair keccak256
- Proofs verify with OpenZeppelin's `MerkleProof`

The owner signs:

```
BindingBatch { bytes32 root; uint32 leafCount; address device; uint64 issuedAt }
```

### Other messages

| Message              | Signed by     | Fields                                                          |
| -------------------- | ------------- | --------------------------------------------------------------- |
| `Delegation`         | Owner key     | owner, delegate, delegatePublicKey, issuedAt, expiresAt         |
| `BindingAttestation` | Key D         | contract, tokenId, owner, device, sequence, issuedAt, expiresAt |
| `DeviceChallenge`    | Device key    | nonce, contract, tokenId, issuedAt, expiresAt                   |
| `MintVoucher`        | Developer key | contract, productId, recipient, price, nonce, expiresAt         |

Test vectors for the Merkle tree are generated with OpenZeppelin's JavaScript `@openzeppelin/merkle-tree` and checked against the C# implementation.

---

## Library API surface

Every service is an interface with a public default class implementing it. `SteleClient.Create(options)` wires everything for developers who don't use dependency injection; `services.AddEtherealStele(options)` does the same for those who do.

### Value types (`readonly record struct`)

| Type         | Purpose                                                                                           |
| ------------ | ------------------------------------------------------------------------------------------------- |
| `EthAddress` | Validated, normalized Ethereum address                                                            |
| `Hash32`     | 32-byte hash (keccak256 results, Merkle roots, key commitments)                                   |
| `ProductId`  | Product identifier within a developer's contract                                                  |
| `LicenseRef` | Chain ID + contract address + token ID; identifies one token globally                             |
| `LicenseId`  | Human-readable certificate ID derived from a `LicenseRef`, with checksum; format, parse, validate |

### Records

| Namespace                    | Records                                                                                                                                                       |
| ---------------------------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `EtherealStele`              | `SteleOptions` _(class)_                                                                                                                                      |
| `EtherealStele.Licensing`    | `ProductInfo`, `LicenseInfo`, `MintRequest`, `MintResult`, `MintVoucher`, `SignedMintVoucher`                                                                 |
| `EtherealStele.Identity`     | `Delegation`, `SignedDelegation`                                                                                                                              |
| `EtherealStele.Binding`      | `BindingLeaf`, `BindingBatch`, `SignedBindingBatch`, `DeviceBinding`, `BindingAttestation`, `SignedAttestation`, `DeviceChallenge`, `DeviceChallengeResponse` |
| `EtherealStele.Verification` | `VerificationResult`                                                                                                                                          |
| `EtherealStele.Certificates` | `CertificateTemplate`, `CertificateData`                                                                                                                      |
| `EtherealStele.Assets`       | `AssetContainerHeader`, `AssetContainer`, `WrappedContentKey`, `ContentKeyRequest`                                                                            |

### Enums

| Enum                  | Values (initial)                                                                                                                                                                                                |
| --------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `ProductKind`         | `License`, `Asset`                                                                                                                                                                                              |
| `MintMode`            | `OnDemand`, `PreMint`, `LazyVoucher`                                                                                                                                                                            |
| `VerificationFailure` | `None`, `AttestationExpired`, `AttestationSignatureInvalid`, `DelegationInvalid`, `DelegationExpired`, `BindingProofInvalid`, `NotOwner`, `DeviceMismatch`, `ChallengeFailed`, `WrongChain`, `ChainUnavailable` |

### Services

| Interface               | Default class                                                          | Used by                        |
| ----------------------- | ---------------------------------------------------------------------- | ------------------------------ |
| `IChainClient`          | `ChainClient`                                                          | All                            |
| `ITransactionService`   | `TransactionService`                                                   | Minter, Wallet                 |
| `ILicenseContract`      | `LicenseContract`                                                      | All (wraps generated bindings) |
| `IOwnerSigner`          | `KeystoreOwnerSigner`, `TrezorOwnerSigner`, `LedgerOwnerSigner`        | Wallet, Minter                 |
| `IKeyStore`             | `EncryptedKeyStore`                                                    | Wallet, Minter                 |
| `IDelegateKeyStore`     | `DelegateKeyStore`                                                     | Wallet                         |
| `IDeviceKeyProvider`    | `DeviceKeyProvider`                                                    | Wallet, Checker                |
| `ILicenseIssuer`        | `LicenseIssuer`                                                        | Minter, storefront             |
| `ILicenseQuery`         | `LicenseQuery`                                                         | Wallet                         |
| `IDelegationService`    | `DelegationService`                                                    | Wallet, storefront, Checker    |
| `IMerkleTree`           | `StandardMerkleTree`                                                   | Wallet, Checker                |
| `IDeviceBindingService` | `DeviceBindingService`                                                 | Wallet, Checker                |
| `IAttestationIssuer`    | `AttestationIssuer`                                                    | Wallet                         |
| `ILicenseVerifier`      | `LicenseVerifier`                                                      | Checker                        |
| `ICertificateRenderer`  | `SvgCertificateRenderer`                                               | Minter, Wallet                 |
| `ISvgSanitizer`         | `SvgSanitizer`                                                         | Minter                         |
| `ICertificateStore`     | `InMemoryCertificateStore` _(Minter provides the IPFS implementation)_ | Minter                         |
| `IContentKeyWrapper`    | `EciesKeyWrapper`                                                      | Storefront, Wallet             |
| `IContentKeyVault`      | `ContentKeyVault`                                                      | Wallet, storefront             |
| `IContentKeyClient`     | `StorefrontContentKeyClient`                                           | Wallet                         |
| `IAssetPackager`        | `AssetPackager`                                                        | Minter                         |
| `IAssetDecryptor`       | `AssetDecryptor`                                                       | Checker                        |

### Entry points

| Type                          | Purpose                                                                        |
| ----------------------------- | ------------------------------------------------------------------------------ |
| `SteleClient`                 | Facade exposing all services as properties; `SteleClient.Create(SteleOptions)` |
| `ServiceCollectionExtensions` | `AddEtherealStele(options)` and `AddEtherealSteleFakes()`                      |

### Exceptions

`SteleException` (base), `ChainUnavailableException`, `WrongChainException`, `ContractNotFoundException`, `TransactionRevertedException`, `SignatureInvalidException`, `HardwareWalletException`, `AssetDecryptionException`

### Testing package (`EtherealStele.Testing`)

In-memory fakes for every service interface (for example `FakeChainClient`, `FakeLicenseContract`, `InMemoryKeyStore`) so Minter, Wallet, and Checker can build before the chain-backed implementations exist.

---

## Roadmap

The design above is the target. The first milestone is a **one-week proof of concept** that demonstrates the core idea end to end on a local chain: mint → bind → attest → verify → decrypt. Everything else is [deferred](#deferred-after-the-proof-of-concept).

### Proof-of-concept simplifications

| Area         | Proof of concept                                            | Full design                                |
| ------------ | ----------------------------------------------------------- | ------------------------------------------ |
| Network      | Local Anvil chain only                                      | Sepolia for demos; mainnet or L2 later     |
| Owner keys   | Keystore only                                               | Plus Trezor and Ledger                     |
| Device key   | Key D also serves as the device key                         | Separate device key, TPM-backed            |
| Minting      | On-demand only, no price                                    | Plus pre-mint, lazy vouchers, paid sales   |
| Storefront   | Simulated inside Minter (mint and wrap the key in one step) | Developer-run service with key re-delivery |
| Certificates | Rendered to a local SVG file; templates are trusted         | IPFS storage, `SvgSanitizer`               |
| Chain access | Single RPC, no retries                                      | Retries, nonce management, confirmations   |
| Royalties    | Skipped                                                     | ERC-2981                                   |

### Proof-of-concept types

Only these need to exist for the proof of concept. The rest of the [API surface](#library-api-surface) comes later.

| Kind        | Types                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                           |
| ----------- | ----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Value types | `EthAddress`, `Hash32`, `ProductId`, `LicenseRef`, `LicenseId`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                  |
| Records     | `ProductInfo`, `LicenseInfo`, `MintRequest`, `MintResult`, `Delegation`, `SignedDelegation`, `BindingLeaf`, `BindingBatch`, `SignedBindingBatch`, `DeviceBinding`, `BindingAttestation`, `SignedAttestation`, `DeviceChallenge`, `DeviceChallengeResponse`, `VerificationResult`, `CertificateTemplate`, `CertificateData`, `AssetContainerHeader`, `AssetContainer`, `WrappedContentKey`                                                                                                                                                                                                       |
| Enums       | `ProductKind`, `VerificationFailure`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                            |
| Services    | `IChainClient`/`ChainClient`, `ILicenseContract`/`LicenseContract`, `IOwnerSigner`/`KeystoreOwnerSigner`, `IDelegateKeyStore`/`DelegateKeyStore`, `ILicenseIssuer`/`LicenseIssuer`, `ILicenseQuery`/`LicenseQuery`, `IDelegationService`/`DelegationService`, `IMerkleTree`/`StandardMerkleTree`, `IDeviceBindingService`/`DeviceBindingService`, `IAttestationIssuer`/`AttestationIssuer`, `ILicenseVerifier`/`LicenseVerifier`, `ICertificateRenderer`/`SvgCertificateRenderer`, `IContentKeyWrapper`/`EciesKeyWrapper`, `IAssetPackager`/`AssetPackager`, `IAssetDecryptor`/`AssetDecryptor` |
| Entry point | `SteleClient`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                                   |
| Exceptions  | `SteleException`, `ChainUnavailableException`, `SignatureInvalidException`, `AssetDecryptionException`                                                                                                                                                                                                                                                                                                                                                                                                                                                                                          |

### Day 1: Foundation and API freeze

- [x] Choose target framework (`net10.0` recommended)
- [x] Proof-of-concept value types, records, enums, and interfaces with XML doc comments
- [x] `EtherealSteleLicense.sol`: ERC-721 + AccessControl, product registry (kind, content-key hash), `MINTER_ROLE` mint, `tokenURI`
- [x] Anvil script: start chain, fund accounts, deploy contract
- [x] Generate C# bindings with the Nethereum code generator
- [x] Freeze the interfaces so Minter, Wallet, and Checker can start

### Day 1 API freeze

Use the interfaces in `EtherealStele/Services.cs` as the app-facing API for the proof of concept. Exchange the library's C# models across app boundaries. The generated Nethereum bindings are internal to the library.

| App     | API to build against                                                                                                                                                                              |
| ------- | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Minter  | `ILicenseContract.RegisterProductAsync`, `ILicenseIssuer`, `ICertificateRenderer`, `IAssetPackager`, and `IContentKeyWrapper.Wrap`. Use the local Anvil script for deployment during development. |
| Wallet  | `ILicenseQuery`, `IOwnerSigner`, `IDelegateKeyStore`, `IDelegationService`, `IDeviceBindingService`, `IAttestationIssuer`, and `IContentKeyWrapper.Unwrap`.                                       |
| Checker | `ILicenseVerifier` for the NFT flow and `IAssetDecryptor` for assets after verification. Use `TokenVerifier` for a product explicitly configured for signed-token verification.                   |

The proof of concept also includes `EtherealStele.Core.TokenIssuer` and `TokenVerifier` for off-chain signed licenses. Checker selects the verification flow from the product's configuration. A signed token checks issuer, software ID, and expiry. It does not prove current NFT ownership or device binding and cannot substitute for NFT verification when that flow is required.

The NFT API uses `Signed<T>` for signed messages. Asset containers identify their product by chain ID, contract address, and product ID. Some services are still stubs. Their implementation belongs to the later milestones below.

### Local contract development

To deploy locally, install Node.js and Foundry (`anvil` and `cast` on your PATH), then run from the repository root:

```bash
npm --prefix contracts ci
bash contracts/anvil.sh
```

The script starts a fresh chain at `http://127.0.0.1:8545` (chain ID `31337`) with two pre-funded development accounts and prints the deployed contract address. Press Ctrl+C to stop it. Set `ANVIL_PORT` if the default port is taken.

Run `bash contracts/anvil.sh --smoke` to deploy, register a sample product, mint a license, verify its owner and metadata URI, and stop the node.

Regenerate the internal C# bindings with `npm --prefix contracts run generate-bindings` after changing the contract. Commit the updated files under `EtherealStele/Generated` with the Solidity changes.

With local Anvil running, run `dotnet run --project contracts/smoke` to deploy a fresh contract from C# and verify registration, minting, ownership, and metadata. Pass `-- PORT` after the project path to use a different local port.

### Day 2: Chain, keys, and minting

- [x] `ChainClient` with chain-ID guard; `LicenseContract`
- [x] `KeystoreOwnerSigner` and `DelegateKeyStore`
- [x] EIP-712 signing and signer recovery
- [x] `LicenseId` derivation and checksum
- [x] `LicenseIssuer` (on-demand mint) and `LicenseQuery`

### Day 3: Delegation and binding

- [x] `DelegationService`: create, sign, verify
- [x] `StandardMerkleTree`, checked against at least one test vector from `@openzeppelin/merkle-tree`
- [x] `DeviceBindingService`: batch bind with one owner confirmation
- [x] `AttestationIssuer`: 24-hour attestations

Run `dotnet run --file contracts/check-merkle-vector.cs` to check the C# tree against the OpenZeppelin root and proof.

### Day 4: Verification, certificates, and assets

- [x] `LicenseVerifier`: full verification chain with `VerificationResult` reasons
- [x] `SvgCertificateRenderer`: placeholder replacement with XML escaping
- [x] `AssetPackager`, `EciesKeyWrapper`, and `AssetDecryptor` (zip payload, AES-GCM)

Run `dotnet run --file contracts/check-license-verifier.cs` to check verification, challenge replay rejection, ownership changes, and offline expiry with a simulated chain.

Run `dotnet run --file contracts/check-assets.cs` to check ZIP encryption, serialization, wrapped-key delivery, and tamper rejection. The v1 container uses a fixed binary header authenticated by AES-GCM and supports ZIP payloads up to 256 MiB. Before decrypting, callers must verify the license and match the container's chain, contract, product, and content-key hash against the licensed on-chain product. The decryptor authenticates the container and returns ZIP bytes for the caller to handle.

Certificate templates use an SVG root with `xmlns="http://www.w3.org/2000/svg"`. Supported placeholders in text and attribute values are `{{licenseId}}`, `{{chainId}}`, `{{contract}}`, `{{tokenId}}`, `{{owner}}`, `{{tokenUri}}`, `{{productId}}`, and `{{productKind}}`. Unknown placeholders are preserved. Use trusted SVG templates and place untrusted metadata in display text or inert attributes. XML escaping preserves the document structure and does not sanitize SVG scripts, CSS, or URLs.

### Day 5: Integration and demo

- [x] `SteleClient.Create`
- [x] End-to-end console demo: deploy → mint → bind → attest → verify → decrypt
- [x] Resale demo: transfer the token and show verification fail with `NotOwner`
- [x] Integrate Minter, Wallet, and Checker; fix issues
- [x] Update this README with what was built

### Desktop demo

Start Anvil with `bash contracts/anvil.sh`. Launch Minter, Wallet, and Checker in separate terminals with `dotnet run --project Minter`, `dotnet run --project Wallet`, and `dotnet run --project Checker`. Use the same RPC URL and chain ID in all three.

To mint a software license from Minter, start local Anvil and run `dotnet run --project Minter`. Connect with a developer keystore whose address has test ETH on that chain. Enter a product name and symbol, leave the kind set to `License`, and select **Deploy and register product**. Open **Mint**, enter the recipient's Ethereum address, and select **Mint** to see the token ID and transaction hash.

Run `dotnet run --project Wallet` to create or unlock the recipient's keystore on the same chain. Use the owner address shown in Wallet as Minter's recipient. In Wallet, sign a delegation, then open **Licenses** and add the contract address and token ID from Minter. Select the license and choose **Bind selected to this computer**. Wallet signs one batch and issues an attestation for each selected license. Wallet saves the encrypted keys locally and keeps the current proofs in memory.

Select one bound license and choose **Export for Checker** to save its signed proof as JSON. On the same device, run `dotnet run --project Checker`, select **Load from Wallet**, and open that JSON file. Point Checker at the local delegate keystore (the Wallet owner keystore path plus `.delegate`), enter the Wallet password, and select **Verify license**. The JSON contains signed proof data. The delegate private key stays in its encrypted keystore and signs a fresh challenge locally.

For an **encrypted asset**:

1. In Wallet, copy the owner address and delegate public key. These are the buyer details Minter needs.
2. In Minter, choose **Asset**, browse to a ZIP, and select **Deploy and register product**. Minter writes an encrypted `.stele` bundle beside the original ZIP and registers the content-key hash on-chain. In **Mint**, enter the buyer's owner address and delegate public key. Minting displays the path of the buyer's `.wrapped-key` file. **Export last certificate** saves an SVG for the most recent mint.
3. In Wallet, add the minted contract and token ID, select and bind the license, then choose **Import wrapped key**. Wallet checks the key against the on-chain commitment. Use **Export for Checker** to put the encrypted key envelope alongside the signed proofs in the JSON export.
4. In Checker, load that proof, browse to the `.stele` bundle, enter an existing output folder and the delegate keystore password, then select **Decrypt**. Checker re-verifies ownership online and checks the bundle against the licensed product before saving a ZIP.

For this proof of concept, hand the buyer the encrypted bundle and their wrapped-key file manually. Minter keeps the publisher's asset key in memory for the current connection. Wallet keeps the current bindings, attestations, and imported envelopes in memory. Checker saves a ZIP without extracting its contents or overwriting an existing output.

With local Anvil running, `dotnet run --file contracts/check-desktop-flow.cs` exercises the desktop command handlers without opening the windows. The check mints an asset, exports an SVG, imports the wrapped key, recovers the original ZIP byte for byte, and confirms that tampering produces no output. Pass a different port after `--` if needed.

### Team work during the week

| Team        | Proof-of-concept scope                                                                                       |
| ----------- | ------------------------------------------------------------------------------------------------------------ |
| **Minter**  | Deploy contract, define a license product and an asset product, mint, render a certificate, package an asset |
| **Wallet**  | Create keystore, sign delegation, batch bind, issue attestations, store content keys                         |
| **Checker** | Verify license and binding, device challenge, decrypt an asset                                               |

**Stretch goals:** machine-move flow, `AddEtherealStele` DI extension, `EtherealStele.Testing` fakes.

### Deferred (after the proof of concept)

- [ ] Hardware wallets (`TrezorOwnerSigner`, `LedgerOwnerSigner`)
- [ ] Pre-mint, lazy-mint vouchers, paid mint, withdraw
- [ ] Storefront service and content-key re-delivery after resale (`ContentKeyVault`, `StorefrontContentKeyClient`)
- [ ] ERC-2981 royalties
- [ ] `SvgSanitizer` and IPFS `ICertificateStore`
- [ ] Separate TPM-backed device key (`DeviceKeyProvider`)
- [ ] `TransactionService`: retries, nonce management, confirmations, second RPC provider
- [ ] Sepolia deployment
- [ ] Contract tests, integration tests, and CI
- [ ] Threat-model document
- [ ] Content-key rotation plan

---

## Security model

Be explicit with every team: when open-source software decrypts an asset on the user's machine, a determined user can extract it. The goal is **"only license holders obtain keys through normal use,"** not unbreakable protection.

- No secrets in source, config, or logs (private keys, mnemonics, content keys).
- Chain ID and contract address are bound into every signed message or leaf.
- Nonces and expiry on all challenges, vouchers, delegations, and attestations.
- Authenticated encryption only (AES-GCM); never reuse a nonce with the same key.
- Content keys never go on-chain, even wrapped; only their hashes do.
- Wallet is open source, so a modified Wallet could attest for more than one device; delegation expiry limits this.
- A seller keeps a copy of content keys after resale; this is accepted.
- The visible `LicenseId` is public and is not a credential.
- Certificate templates are untrusted input and are sanitized before rendering.
- Consider a second RPC provider or confirmation depth for high-value checks.

---

## Open questions

- **Delegation lifetime:** trade-off between hardware-wallet prompts and how long a machine you moved away from keeps working.
- **Key D vs. device key:** use one key for both (simpler) or keep them separate (device key in the TPM)?
- **Minting modes in v0.1:** on-demand, pre-mint, and lazy vouchers, or a subset?
- **Storefront ownership:** none of the three demo projects owns the storefront. Is it a fifth project, part of Minter, or simulated for the demo?
- **Production network:** Sepolia for demos; mainnet or an L2 for production?
- **Lost owner key:** what happens to licenses if the owner loses their wallet?
- **Non-.NET consumers:** publish a format spec (container, messages, Merkle tree) alongside the library?
