# Ethereal Stele: A Guide to the Pieces

Ethereal Stele lets you sell software (or digital content like music, art, or game levels) where the **license is a token on the Ethereum blockchain**. Whoever owns the token is allowed to use the software. If they sell or give the token to someone else, the license goes with it automatically.

This guide explains every piece of the library, grouped by **who needs it**. Most people only need the first group.

---

## The Big Picture in One Analogy

Think of a **concert ticket**:

| Real world | Ethereal Stele |
|---|---|
| The concert ticket | The license **token** (an NFT) on the blockchain |
| Your photo ID | Your **owner key**, which proves you own the token |
| A permission slip you sign so a friend can hold your ticket for you | A **delegation**, which lets a helper key on your computer act for you |
| Writing "I'm using this ticket at the north gate" on a list | A **device binding**, which says which computer a license is being used on |
| A wristband that's good for 24 hours | An **attestation**, which lets the program run for a day without internet |
| The gate guard asking you a quick question only you can answer | A **challenge**, which proves the request is coming from the right computer right now |
| A locked box you can only open with the right key | An **asset container**, which holds encrypted content |

Keep this table in mind. Every class below is one of these ideas turned into code.

---

## Groups at a Glance

| Group | `using` statement | Who uses it | What it's for |
|---|---|---|---|
| **1. License Checking** (main) | `using EtherealStele;` | Anyone adding a license check to their app | Asking "is this person allowed to run my program?" |
| **2. Locked Content** | `using EtherealStele.Assets;` | Developers selling content, not just programs | Locking and unlocking files |
| **3. Proofs** | `using EtherealStele.Proofs;` | The Wallet app | Making the paperwork the license check reads |
| **4. Signed Messages** | `using EtherealStele.Messages;` | The Wallet and the library itself | The exact "forms" that get signed |
| **5. The Smart Contract** | *(not C#)* | The Minter app | The token itself, living on the blockchain |

If you're a developer who just wants to protect your program, **you only need Group 1**. The other groups exist so the library and its tools can do their jobs, and you can ignore them.

---

## Group 1: License Checking (the main group)

```csharp
using EtherealStele;
```

This is the front door. It answers one question: **"Is this computer allowed to run this program right now?"**

### `LicenseVerifier`
The guard at the gate. You create one when your program starts, and you ask it to check a license.

- **`CreateChallenge(license)`** makes a fresh "pop quiz" for the user's computer to answer. Each quiz is random and expires quickly, so an old answer can't be copied and reused.
- **`VerifyAsync(...)`** runs every check, one after another, and stops at the first one that fails. It checks:
  1. Is this the right blockchain? (Like checking that a ticket is for this concert, not a different one.)
  2. Did the owner really give this computer permission? *(the delegation)*
  3. Is this license really assigned to this computer? *(the binding)*
  4. Is the 24-hour wristband still good? *(the attestation)*
  5. Did this computer answer the pop quiz correctly? *(the challenge)*
  6. Does the blockchain say this person still owns the token?

  If the internet is down, step 6 can't happen. In that case, a still-valid 24-hour wristband counts instead, so people can use what they paid for on a plane.

> **Why "Async"?** Checking the blockchain means talking to a server over the internet, which takes time. `Async` methods let your program keep running while it waits, instead of freezing.

### `VerificationResult`
The guard's answer.

- **`IsValid`** is `true` if everything passed. This is usually the only thing you need to look at.
- **`Failure`** tells you *which* check failed, if one did.
- **`CheckedOnChain`** is `true` if the blockchain was actually checked, or `false` if the 24-hour wristband was used instead because the user was offline.

### `VerificationFailure`
A list (an `enum`) of every reason a check can fail. You can use it to show a helpful message instead of just "No."

| Value | Plain English |
|---|---|
| `None` | Nothing failed. You're good! |
| `AttestationExpired` | The 24-hour wristband ran out. Connect to the internet to get a new one. |
| `AttestationSignatureInvalid` | The wristband is fake or was tampered with. |
| `DelegationInvalid` | The permission slip is fake or was tampered with. |
| `DelegationExpired` | The permission slip ran out. The owner needs to sign a new one. |
| `BindingProofInvalid` | The "this computer" paperwork doesn't check out. |
| `NotOwner` | This person doesn't own the token anymore (maybe they sold it). |
| `DeviceMismatch` | The license is assigned to a different computer. |
| `ChallengeFailed` | This computer couldn't answer the pop quiz. |
| `WrongChain` | The license is from a different blockchain. |
| `ChainUnavailable` | Couldn't reach the blockchain, and there's no valid wristband to fall back on. |

### `LicenseRef`
A license's "address." It holds three things that together point to exactly one token anywhere:

- **`ChainId`**: which blockchain (like which country)
- **`Contract`**: which product (like which street)
- **`TokenId`**: which copy of the product (like which house number)

### `ProductKind`
Says what a token unlocks:

- **`License`**: a program that checks for the token before it runs. Nothing is locked or encrypted.
- **`Asset`**: a bundle of files that's locked, and the token is needed to unlock it.

---

## Group 2: Locked Content

```csharp
using EtherealStele.Assets;
```

You only need this if you sell **content** (files like images, music, or levels) rather than a program that checks a license. The idea is simple: lock the files in a box, and only token owners get the key.

### `AssetContainer`
The locked box. Inside it is a zip file full of your content, scrambled so it's useless without the key.

- **`Encrypt(...)`** locks a zip file into a box. (Used by the developer, before selling.)
- **`Decrypt(contentKey)`** unlocks the box and gives back the zip file. (Used on the buyer's computer.)
- **`WriteAsync` / `ReadAsync`** save the box to a file and load it again.

> **Encryption** means scrambling data so it looks like random noise. Only someone with the right key can unscramble it. Ethereal Stele uses AES-GCM, a standard, well-tested method that also detects if anyone changed the scrambled data.

### `AssetContainerHeader`
The label on the outside of the box. It's **not** locked, so anyone can read it. It says which blockchain and product the box belongs to, and includes a "fingerprint" of the correct key. The label is also glued to the box: if anyone changes the label, the box won't open.

### `ContentKeys`
Tools for handling the key to the box.

- **`Generate()`** makes a brand-new random key.
- **`Hash(key)`** makes a **fingerprint** of the key. A fingerprint (called a *hash*) is a short code that's easy to make from the key but impossible to turn back into the key. The fingerprint is stored on the blockchain so anyone can check they have the right key without the key itself ever being public.
- **`Wrap(key, publicKey)`** puts the key inside a tiny lockbox that **only one specific computer** can open. This is how the key is safely delivered to a buyer.
- **`Unwrap(envelope, keyD)`** opens that tiny lockbox on the buyer's computer.

---

## Group 3: Proofs

```csharp
using EtherealStele.Proofs;
```

This group is mostly for the **Wallet** app (the program a buyer runs to manage their licenses). It creates the paperwork that Group 1 checks. If you're only adding a license check to your app, you don't need this group.

### `DeviceBinding`
A complete packet proving "this token is assigned to this computer." It holds:

- **`Leaf`**: the line on the list for this one token
- **`Proof`**: evidence that the line really is on the signed list
- **`Batch`**: the list summary the owner signed

### `DeviceBindings`
- **`Bind(...)`** takes a stack of tokens, assigns them all to one computer, and gets the owner to sign **just once** for the whole stack.
- **`Verify(...)`** checks that a `DeviceBinding` is real.

> **How can one signature cover many tokens?** Through a **Merkle tree**. Picture a tournament bracket: each token starts at the bottom, pairs get combined, and those combine again, until there's one "winner" at the top called the **root**. The owner signs only the root. To prove one token was in the bracket, you show the path from that token up to the root. That path is the `Proof`. Change any token and the root changes, so nobody can sneak in a token that wasn't there.

### `Attestations`
- **`Issue(...)`** creates a fresh 24-hour wristband for a binding. The Wallet does this whenever it's online, so the user's programs keep working for a day even if the internet goes out.
- **`DefaultLifetime`** is how long a wristband lasts: 24 hours.

---

## Group 4: Signed Messages

```csharp
using EtherealStele.Messages;
```

These are the **forms** that get signed. Each one is a simple class whose fields are filled in and then signed with a key. You rarely create these by hand. Groups 1 and 3 do it for you.

> **What's a digital signature?** It's like a signature on paper, but backed by math. Only the holder of a private key can create it, but anyone can check it. If even one letter of the signed form changes, the signature stops matching.

> **Why all the `[Struct]` and `[Parameter]` tags?** They tell Nethereum (the library that talks to Ethereum) exactly how to lay out each form before signing. The names and order in those tags are the official format, so **don't change them** once anyone has signed anything. Old signatures would stop working.

| Class | The form | Signed by |
|---|---|---|
| `Delegation` | Permission slip: "My helper key on this computer can act for me until this date." | Owner key |
| `BindingLeaf` | One line on the list: "Token #X is used on computer Y." | *(not signed alone; part of a batch)* |
| `BindingBatch` | List summary: "I approve every line in this list." | Owner key |
| `BindingAttestation` | 24-hour wristband: "This binding is still current." | Helper key (key D) |
| `DeviceChallenge` | The pop quiz from the license checker. | Helper key (key D) answers it |

### `Signed<T>`
A form paired with its signature. `T` stands for whichever form it is. For example, `Signed<Delegation>` is a signed permission slip.

> **What's `<T>`?** It's called a **generic**. Instead of writing `SignedDelegation`, `SignedBatch`, `SignedAttestation`, and so on, one class works for all of them. You fill in the type when you use it.

### `SteleSigning`
The signing machine. It makes sure every form is signed the same official way.

- **`Sign(form, ...)`** signs a form.
- **`Recover(signedForm, ...)`** works backward from a signature to find **who** signed it. The library then compares that to who *should* have signed it.

---

## Group 5: The Smart Contract (not C#)

**`EtherealSteleLicense.sol`** is a small program that lives **on the blockchain itself**. Each product a developer sells gets its own copy. It:

- Keeps track of who owns each token
- Lets the developer (and only the developer) create new tokens
- Remembers whether the product is a `License` or an `Asset`, and for assets, stores the key fingerprint

The **Minter** app uses this to create products and tokens. Nethereum automatically generates C# code for talking to it, so nobody on the team writes that part by hand.

---

## Who Has What Key?

Keys come up everywhere, so here's a summary:

| Key | Who holds it | What it signs | Think of it as |
|---|---|---|---|
| **Owner key** | The buyer, in their crypto wallet | Delegations and binding batches | Your photo ID. Kept safe and used rarely. |
| **Key D** (helper / device key) | The Wallet app, on one computer | Attestations and challenge answers | A trusted badge for one computer. Used often. |
| **Content key** | Locked in each asset box | Nothing. It unlocks content. | The key to a locked box. |

The owner key is used as little as possible. Key D does the day-to-day work, so the owner key can stay locked away.

---

## Words to Know

- **Blockchain**: a shared public record that nobody can secretly edit. Ethereum is one.
- **Token / NFT**: a one-of-a-kind item recorded on the blockchain. Here, it *is* the license.
- **Smart contract**: a program that runs on the blockchain.
- **Chain ID**: a number saying which blockchain you mean (the real one, a test one, etc.).
- **Address**: a public ID on the blockchain, like `0x3f5C…`. Safe to share.
- **Private key**: the secret that lets you sign. **Never** share it.
- **Hash**: a short fingerprint of some data. It can't be reversed.
- **Encryption**: scrambling data so only someone with the key can read it.
- **Nonce**: a random number that's used only once, so old messages can't be replayed.
- **Nethereum**: the C# library Ethereal Stele uses to talk to Ethereum.
