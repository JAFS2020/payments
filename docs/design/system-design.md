# System design

## Context

```mermaid
flowchart LR
  cashier([Cashier]) --> register
  supervisor([Supervisor]) --> register
  auditor([Auditor]) --> register
  register[Cauce Payments<br/>Charges with or without internet] --> bank[(Bank<br/>simulated)]
```

## Containers

The same core runs in two places. Only the browser version is published.

```mermaid
flowchart TB
  subgraph browser[Browser: published]
    page[Screens<br/>Blazor WebAssembly] -->|HTTP| worker[Service worker<br/>offline copy and /api]
    worker -->|message| coreA[Core<br/>C# rules]
    page --> vault[Vault<br/>Web Crypto]
    vault --> disk[(IndexedDB<br/>encrypted)]
    coreA --> disk
  end
  subgraph server[Server: tested, not deployed]
    api[API<br/>ASP.NET Core] --> coreB[Core<br/>the same C# rules]
  end
  contract{{Same contract tests}} -.-> worker
  contract -.-> api
```

The contract tests call the router that sits behind the service worker, and the API over HTTP.

## Components of the core

```mermaid
flowchart LR
  subgraph Counter
    Till --> PaymentClient
  end
  subgraph Application
    ApiRouter --> Bank
  end
  subgraph Domain
    Payment
    PaymentPolicy
    AuditTrail
  end
  PaymentClient -->|IPaymentApi| ApiRouter
  Till -->|IDeviceVault| V[(vault)]
  Bank --> Domain
  Bank -->|IBankStore| S[(store)]
  Bank -->|ISignatureVerifier| C[cryptography]
```

Dependencies point to the domain. The core has no packages, so it runs anywhere .NET runs. .NET in the browser has no ECDSA or AES: the web adapter uses the Web Crypto API and the server adapter uses .NET. The signature format is the same (P-256, SHA-256, IEEE P1363).

## The life of a payment

```mermaid
sequenceDiagram
  participant Till
  participant Vault
  participant Bank
  Till->>Vault: Seal the payment
  Vault->>Vault: Key, place in the chain, signature, encryption
  Vault-->>Till: Saved
  Till->>Bank: Send
  Bank--xTill: The answer is lost
  Note over Till: Nobody knows what happened, so it asks again
  Till->>Bank: Send the same payment
  Bank-->>Till: 409, already charged
  Till->>Vault: Forget it
```

The payment and its place in the chain are saved in one transaction. The device forgets it only after the bank has it.

```mermaid
stateDiagram-v2
  [*] --> Paid
  [*] --> InReview: card above 3,000
  [*] --> Declined: over the limit
  InReview --> Paid: approve
  InReview --> Declined: decline
  Paid --> PartlyRefunded: return part
  Paid --> Refunded: return all
  PartlyRefunded --> PartlyRefunded: return part
  PartlyRefunded --> Refunded: return the rest
```

## Data

```mermaid
erDiagram
  DEVICE ||--o{ PAYMENT : signs
  BANK ||--o{ PAYMENT : keeps
  BANK ||--|| AUDIT_TRAIL : keeps
  AUDIT_TRAIL ||--o{ ENTRY : links
  DEVICE {
    string publicKey
    int sequence
    string link
    bool blocked
  }
  PAYMENT {
    int number
    string key
    long cents
    string method
    string status
    long refundedCents
  }
  ENTRY {
    int position
    string actor
    string action
    string previous
    string hash
  }
```

Money is always whole cents. Only the last 500 records stay active, so months of use do not fill the memory.

## When something fails

| Failure                              | Answer                                                    |
| ------------------------------------ | --------------------------------------------------------- |
| Double tap or lost answer            | The key was already used: `409`, and the money moves once |
| Power cut in the middle of a payment | It is found when the page opens and sent again            |
| Bank down                            | Pauses of 1, 2 and 4 seconds. The till keeps selling      |
| Doubtful payment                     | On hold for a person (`202`)                              |
| Refund sent twice                    | It carries its own key and never exceeds the paid amount  |
| Two tabs open                        | Only one has the register                                 |

## What production would add

An identity provider with passkeys instead of the role header, a database with a unique index on the payment key, an outbox to notify other systems, and OpenTelemetry. Real cards also need a certified payment provider.
