# Threat model

What we protect: the money, the history and the trust of the customer. Who attacks: a dishonest employee, a thief with the device, or someone on the network.

| Threat (STRIDE)        | Attack                           | Defense                                        | Proof                                           |
| ---------------------- | -------------------------------- | ---------------------------------------------- | ----------------------------------------------- |
| Spoofing               | A device that nobody registered  | Signature with the key of the device: `401`    | `A_payment_from_an_unknown_device_is_rejected`  |
| Tampering              | Change 120.00 to 1.00            | The signature covers every field: `401`        | `A_changed_amount_is_rejected_and_written_down` |
| Tampering              | Delete a saved payment           | The next one does not fit in the chain: `409`  | `A_hidden_payment_is_noticed`                   |
| Repudiation            | "It was not me"                  | Log with a chain of fingerprints               | `A_removed_entry_is_found`                      |
| Information disclosure | Copy the storage of the device   | AES-256-GCM with keys that cannot be exported  | `every trick is caught`                         |
| Denial of service      | Thousands of requests or records | Rate and size limits, and a cap on records     | `Too_many_requests_are_slowed_down`             |
| Elevation of privilege | A cashier returns money          | The API checks the role, not the button: `403` | `Only_a_supervisor_can_return_money`            |

## OWASP Top 10:2025

| Risk                                       | Here                                                                             |
| ------------------------------------------ | -------------------------------------------------------------------------------- |
| A01 Broken Access Control                  | The role is checked in the use case. Denied attempts are written down            |
| A02 Security Misconfiguration              | Strict content policy. No server header. The demo login cannot run in production |
| A03 Software Supply Chain Failures         | Locked versions, pinned actions, no install scripts, audits that stop the build  |
| A04 Cryptographic Failures                 | Platform algorithms only. No key leaves the browser                              |
| A05 Injection                              | No database and no HTML built from text                                          |
| A06 Insecure Design                        | This model, the offline limits and the undo                                      |
| A07 Authentication Failures                | Not applicable: there are no accounts. See the accepted risks                    |
| A08 Software or Data Integrity Failures    | Signed payments. Each file of the offline copy is checked with its hash          |
| A09 Security Logging and Alerting Failures | Log of changes. Alerts would need a server                                       |
| A10 Mishandling of Exceptional Conditions  | Lost answers, power cuts and bad requests have tests                             |

The accepted risks are in [SECURITY.md](../../SECURITY.md).
