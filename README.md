# EtherealStele

EtherealStele is a C# class library that turns Ethereum NFTs into software licenses. Developers self-publish their software (often as a free, open-source download) and sell NFTs that unlock it. A token can be either a **license** (the program checks for it before running) or an **asset** (it unlocks an encrypted content bundle, Roblox-style).

The solution contains four projects:

|Project|Role|
|-|-|
|**EtherealStele**|The class library: chain access, keys, signing, licensing, device binding, certificates, encrypted assets|
|**Minter**|Developer tool: deploy the license contract, define products, mint, render certificates, package assets|
|**Wallet**|End-user app on the licensed machine: holds keys and bindings, issues attestations, stores content keys|
|**Checker**|Embedded in the licensed software: verifies the license and device binding before running or unlocking assets|

**Guiding rule:** consumer projects never reference Nethereum types. EtherealStele owns all blockchain, key, and crypto details and exposes plain C# interfaces, classes, and records.

\---

## Contents

* [Design decisions](#design-decisions)
* [How it works](#how-it-works)
* [Signed message formats](#signed-message-formats)
* [Library API surface](#library-api-surface)
* [Roadmap](#roadmap)
* [Security model](#security-model)
* [Open questions](#open-questions)

\---

## Design decisions

### Settled

|Topic|Decision|
|-|-|
|Publishing model|Developers self-publish. Software may be a free download; the NFT is what's sold. The developer's primary sale is the main path; resales are secondary.|
|Storefront|Each developer runs their own storefront. It mints tokens and delivers content keys.|
|Token standard|ERC-721. One token = one license or one asset.|
|Contract ownership|Each developer deploys their own license contract (via Minter).|
|Product kinds|**License** products (no encryption) and **Asset** products (encrypted content bundle). Set per product.|
|Transferability|Transferable through standard ERC-721 transfers, for compatibility with existing NFT marketplaces.|
|Royalties|ERC-2981 supported. Marketplaces may not honor it, so treat it as a bonus.|
|Fees|Minting fees are acceptable. Products should not be priced below the fees.|
|Certificate image|Each token has its own SVG certificate with a unique, license-key-style ID derived from the token. Minter renders it from on-chain data plus a developer-supplied base SVG.|
|Device binding|Required. Each token is bound to exactly one device. Bindings are per token.|
|Rebinding|Free, instant, unlimited. Owners can move a token to a new machine at any time.|
|Batch binding|Many tokens are bound with one owner confirmation using a Merkle root in OpenZeppelin **StandardMerkleTree** format.|
|Reset on sale|Automatic: a binding is only valid while its owner equals `ownerOf(tokenId)`.|
|Wallet location|Wallet runs on the licensed machine and stores bindings, delegation, attestations, and content keys.|
|Owner keys|Local keystore or external hardware wallet (Trezor, Ledger). The owner key only signs delegations and bindings.|
|Delegate key (key D)|Wallet holds a delegated software key authorized once by the owner. It signs attestations and receives wrapped content keys.|
|Attestations|Wallet issues short-lived attestations signed by key D. Lifetime: **24 hours**. Renewed on demand. This is also the offline grace period.|
|Content key delivery|The storefront wraps the content key to the buyer's key D at purchase, and re-delivers to any current owner who proves ownership (covers resales and lazy mints).|
|Key commitments|The contract stores a hash of each asset product's content key so Wallet can verify a delivered key.|

\---

## How it works

### Keys

|Key|Held by|Signs|Used for|
|-|-|-|-|
|**Owner key**|Keystore or hardware wallet|Delegations, binding batches|Proves ownership of the address that owns tokens|
|**Delegate key (D)**|Wallet's encrypted keystore|Attestations|Day-to-day signing without hardware wallet prompts; content keys are wrapped to it|
|**Device key**|The licensed machine (TPM-backed later)|Device challenges|Proves Checker is running on the bound machine|
|**Developer key**|Developer / storefront|Mints, lazy-mint vouchers|Issuing tokens|

### Flow: primary purchase

1. The buyer's Wallet sends its signed delegation (key D) to the storefront at checkout.
2. The storefront mints the token (on demand, from a pre-minted pool, or by issuing a lazy-mint voucher the buyer redeems).
3. For asset products, the storefront wraps the content key to key D and returns it. Wallet checks it against the on-chain key hash and stores it.
4. Wallet asks the owner to confirm a binding batch (one confirmation for any number of tokens), then issues a 24-hour attestation.

### Flow: launching licensed software

1. Checker asks Wallet for the token's binding and a current attestation.
2. Checker verifies, in order:

   * The attestation is signed by key D and not expired.
   * The delegation from the owner to key D is valid and not expired.
   * The binding's Merkle proof leads to a root signed by the owner.
   * The owner equals `ownerOf(tokenId)` on-chain.
   * The device in the binding matches this machine (device key signs a fresh challenge).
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

\---

## Signed message formats

All typed messages use **EIP-712** with an EtherealStele-wide domain:

```
EIP712Domain { name: "EtherealStele", version: "1", chainId }
```

There is no single `verifyingContract` in the domain because one batch can span several developers' contracts; the contract address is included in each message or leaf instead.

### Binding batch (owner-signed)

Leaves use OpenZeppelin **StandardMerkleTree** format:

* Leaf value types: `\["uint256 chainId", "address contract", "uint256 tokenId", "address device", "uint64 sequence"]`
* Leaf hash: `keccak256(bytes.concat(keccak256(abi.encode(values))))` (double-hashed)
* Internal nodes: sorted-pair keccak256
* Proofs verify with OpenZeppelin's `MerkleProof`

The owner signs:

```
BindingBatch { bytes32 root; uint32 leafCount; address device; uint64 issuedAt }
```

### Other messages

|Message|Signed by|Fields|
|-|-|-|
|`Delegation`|Owner key|owner, delegate, delegatePublicKey, issuedAt, expiresAt|
|`BindingAttestation`|Key D|contract, tokenId, owner, device, sequence, issuedAt, expiresAt|
|`DeviceChallenge`|Device key|nonce, contract, tokenId, issuedAt, expiresAt|
|`MintVoucher`|Developer key|contract, productId, recipient, price, nonce, expiresAt|

Test vectors for the Merkle tree are generated with OpenZeppelin's JavaScript `@openzeppelin/merkle-tree` and checked against the C# implementation.

\---

## Library API surface

Every service is an interface with a public default class implementing it. `SteleClient.Create(options)` wires everything for developers who don't use dependency injection; `services.AddEtherealStele(options)` does the same for those who do.

### Value types (`readonly record struct`)

|Type|Purpose|
|-|-|
|`EthAddress`|Validated, normalized Ethereum address|
|`Hash32`|32-byte hash (keccak256 results, Merkle roots, key commitments)|
|`ProductId`|Product identifier within a developer's contract|
|`LicenseRef`|Chain ID + contract address + token ID; identifies one token globally|
|`LicenseId`|Human-readable certificate ID derived from a `LicenseRef`, with checksum; format, parse, validate|

### Records

|Namespace|Records|
|-|-|
|`EtherealStele`|`SteleOptions` *(class)*|
|`EtherealStele.Licensing`|`ProductInfo`, `LicenseInfo`, `MintRequest`, `MintResult`, `MintVoucher`, `SignedMintVoucher`|
|`EtherealStele.Identity`|`Delegation`, `SignedDelegation`|
|`EtherealStele.Binding`|`BindingLeaf`, `BindingBatch`, `SignedBindingBatch`, `DeviceBinding`, `BindingAttestation`, `SignedAttestation`, `DeviceChallenge`, `DeviceChallengeResponse`|
|`EtherealStele.Verification`|`VerificationResult`|
|`EtherealStele.Certificates`|`CertificateTemplate`, `CertificateData`|
|`EtherealStele.Assets`|`AssetContainerHeader`, `AssetContainer`, `WrappedContentKey`, `ContentKeyRequest`|

### Enums

|Enum|Values (initial)|
|-|-|
|`ProductKind`|`License`, `Asset`|
|`MintMode`|`OnDemand`, `PreMint`, `LazyVoucher`|
|`VerificationFailure`|`None`, `AttestationExpired`, `AttestationSignatureInvalid`, `DelegationInvalid`, `DelegationExpired`, `BindingProofInvalid`, `NotOwner`, `DeviceMismatch`, `ChallengeFailed`, `WrongChain`, `ChainUnavailable`|

### Services

|Interface|Default class|Used by|
|-|-|-|
|`IChainClient`|`ChainClient`|All|
|`ITransactionService`|`TransactionService`|Minter, Wallet|
|`ILicenseContract`|`LicenseContract`|All (wraps generated bindings)|
|`IOwnerSigner`|`KeystoreOwnerSigner`, `TrezorOwnerSigner`, `LedgerOwnerSigner`|Wallet, Minter|
|`IKeyStore`|`EncryptedKeyStore`|Wallet, Minter|
|`IDelegateKeyStore`|`DelegateKeyStore`|Wallet|
|`IDeviceKeyProvider`|`DeviceKeyProvider`|Wallet, Checker|
|`ILicenseIssuer`|`LicenseIssuer`|Minter, storefront|
|`ILicenseQuery`|`LicenseQuery`|Wallet|
|`IDelegationService`|`DelegationService`|Wallet, storefront, Checker|
|`IMerkleTree`|`StandardMerkleTree`|Wallet, Checker|
|`IDeviceBindingService`|`DeviceBindingService`|Wallet, Checker|
|`IAttestationIssuer`|`AttestationIssuer`|Wallet|
|`ILicenseVerifier`|`LicenseVerifier`|Checker|
|`ICertificateRenderer`|`SvgCertificateRenderer`|Minter, Wallet|
|`ISvgSanitizer`|`SvgSanitizer`|Minter|
|`ICertificateStore`|`InMemoryCertificateStore` *(Minter provides the IPFS implementation)*|Minter|
|`IContentKeyWrapper`|`EciesKeyWrapper`|Storefront, Wallet|
|`IContentKeyVault`|`ContentKeyVault`|Wallet, storefront|
|`IContentKeyClient`|`StorefrontContentKeyClient`|Wallet|
|`IAssetPackager`|`AssetPackager`|Minter|
|`IAssetDecryptor`|`AssetDecryptor`|Checker|

### Entry points

|Type|Purpose|
|-|-|
|`SteleClient`|Facade exposing all services as properties; `SteleClient.Create(SteleOptions)`|
|`ServiceCollectionExtensions`|`AddEtherealStele(options)` and `AddEtherealSteleFakes()`|

### Exceptions

`SteleException` (base), `ChainUnavailableException`, `WrongChainException`, `ContractNotFoundException`, `TransactionRevertedException`, `SignatureInvalidException`, `HardwareWalletException`, `AssetDecryptionException`

### Testing package (`EtherealStele.Testing`)

In-memory fakes for every service interface (for example `FakeChainClient`, `FakeLicenseContract`, `InMemoryKeyStore`) so Minter, Wallet, and Checker can build before the chain-backed implementations exist.

\---

## Roadmap

### Phase 0: Decisions and threat model

* \[x] Settle the design decisions above
* \[ ] Resolve [open questions](#open-questions)
* \[ ] Choose target framework (`net8.0` recommended; `netstandard2.1` needs an `IsExternalInit` polyfill for records)
* \[ ] Write the threat-model document and share it with all teams

### Phase 1: API surface and fakes (v0.1 freeze)

* \[ ] Value types and records listed above, with XML doc comments
* \[ ] All service interfaces
* \[ ] `EtherealStele.Testing` fakes
* \[ ] `SteleClient` facade and `AddEtherealStele` / `AddEtherealSteleFakes`
* \[ ] Tag **v0.1** and hand off to Minter, Wallet, and Checker

### Phase 2: Smart contract

* \[ ] `EtherealSteleLicense.sol`: OpenZeppelin ERC-721 + ERC-2981 + AccessControl

  * \[ ] Product registry: `ProductId`, `ProductKind`, content-key hash, price
  * \[ ] Developer mint (`MINTER\_ROLE`) for on-demand and pre-mint
  * \[ ] `redeem(voucher, signature)` for lazy minting with EIP-712 vouchers
  * \[ ] `tokenURI` pointing to certificate metadata
  * \[ ] Withdraw function for sale proceeds
* \[ ] Contract tests (Foundry or Hardhat)
* \[ ] Generate C# bindings with the Nethereum code generator; document regeneration
* \[ ] Deployment helper used by Minter

### Phase 3: Chain access

* \[ ] `ChainClient` with chain-ID guard against the wrong network
* \[ ] Retry and timeout policy; exception types
* \[ ] `TransactionService`: gas estimation, confirmations, revert reasons, nonce management
* \[ ] `LicenseContract` wrapping the generated bindings

### Phase 4: Keys and signing

* \[ ] `EncryptedKeyStore` (Nethereum.KeyStore, HD wallets via Nethereum.HdWallet)
* \[ ] `KeystoreOwnerSigner`
* \[ ] `TrezorOwnerSigner` (Nethereum.Signer.Trezor) and `LedgerOwnerSigner` (Nethereum.Signer.Ledger), with "awaiting device confirmation" reporting
* \[ ] EIP-712 signing and signer recovery for all message types
* \[ ] `DelegateKeyStore` and `DeviceKeyProvider`

### Phase 5: Licensing

* \[ ] `LicenseId` derivation and checksum
* \[ ] `LicenseIssuer`: on-demand mint, pre-mint, lazy-mint vouchers
* \[ ] `LicenseQuery`: owned tokens, metadata, products

### Phase 6: Delegation, binding, and verification

* \[ ] `DelegationService`: create, sign, verify, expire
* \[ ] `StandardMerkleTree`: OpenZeppelin-compatible build, proof, verify; cross-checked against JS test vectors
* \[ ] `DeviceBindingService`: batch bind with one owner confirmation; per-token sequence numbers; release on move
* \[ ] `AttestationIssuer`: 24-hour attestations signed by key D
* \[ ] `LicenseVerifier`: full verification chain with `VerificationResult` reasons

### Phase 7: Certificates

* \[ ] Placeholder syntax and allowed placeholder set for `CertificateTemplate`
* \[ ] `SvgSanitizer`: strip scripts, event handlers, external references; size limit
* \[ ] `SvgCertificateRenderer` with XML escaping of inserted values
* \[ ] `ICertificateStore` contract for Minter's IPFS implementation

### Phase 8: Encrypted assets

* \[ ] Asset container format: header (version, algorithm, product ID, key ID, nonce) + AES-GCM ciphertext and tag; payload is a zip
* \[ ] `AssetPackager`: zip, encrypt, produce content key and key hash
* \[ ] `EciesKeyWrapper`: wrap content keys to secp256k1 public keys (check BouncyCastle via Nethereum before adding libraries)
* \[ ] `ContentKeyVault` and `StorefrontContentKeyClient`
* \[ ] `AssetDecryptor`
* \[ ] Key rotation plan for leaked content keys

### Phase 9: Hardening and CI

* \[ ] Local dev chain script (Anvil) with funded accounts and deployed contract
* \[ ] Integration tests: purchase → bind → attest → verify → decrypt; move; resale
* \[ ] CI job running integration tests against the dev chain
* \[ ] Hardware wallet manual test checklist
* \[ ] End-to-end console demo

### Team handoff (after v0.1)

|Team|Quickstart covers|
|-|-|
|**Minter**|Deploy contract, define products, mint (all three modes), render and store certificates, package assets, IPFS `ICertificateStore`|
|**Wallet**|Owner signers (keystore and hardware), delegation, batch binding, attestations, content key storage, machine moves|
|**Checker**|`LicenseVerifier`, device challenges, offline grace period, asset decryption|

\---

## Security model

Be explicit with every team: when open-source software decrypts an asset on the user's machine, a determined user can extract it. The goal is **"only license holders obtain keys through normal use,"** not unbreakable protection.

* No secrets in source, config, or logs (private keys, mnemonics, content keys).
* Chain ID and contract address are bound into every signed message or leaf.
* Nonces and expiry on all challenges, vouchers, delegations, and attestations.
* Authenticated encryption only (AES-GCM); never reuse a nonce with the same key.
* Content keys never go on-chain, even wrapped; only their hashes do.
* Wallet is open source, so a modified Wallet could attest for more than one device; delegation expiry limits this.
* A seller keeps a copy of content keys after resale; this is accepted.
* The visible `LicenseId` is public and is not a credential.
* Certificate templates are untrusted input and are sanitized before rendering.
* Consider a second RPC provider or confirmation depth for high-value checks.

\---

## Open questions

* **Delegation lifetime:** trade-off between hardware-wallet prompts and how long a machine you moved away from keeps working.
* **Key D vs. device key:** use one key for both (simpler) or keep them separate (device key in the TPM)?
* **Minting modes in v0.1:** on-demand, pre-mint, and lazy vouchers, or a subset?
* **Storefront ownership:** none of the three demo projects owns the storefront. Is it a fifth project, part of Minter, or simulated for the demo?
* **Production network:** Sepolia for demos; mainnet or an L2 for production?
* **Lost owner key:** what happens to licenses if the owner loses their wallet?
* **Non-.NET consumers:** publish a format spec (container, messages, Merkle tree) alongside the library?

