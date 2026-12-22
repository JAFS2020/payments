# Security

## Protections

- There is no server, account or real data. The page never asks for a card number.
- A content security policy allows only files of this site and blocks inline scripts.
- Saved payments are encrypted (AES-256-GCM) and signed (ECDSA P-256) with keys that the browser does not export.
- The API checks the role, the signature, the amounts and the size of every request, and limits their rate.
- NuGet and npm versions are locked. The build stops if a package has a known vulnerability.
- GitHub Actions are pinned to full commit hashes and receive only the permissions they need.

## Accepted risks

- **Low:** someone who controls your browser can use the keys, although not copy them.
- **Low:** the role key is part of the demonstration, not a login. The API refuses to start with it outside development.
- **Low:** GitHub Pages does not allow custom headers, so another site could show this page in a frame. There is nothing of value to misuse.

## Report a problem

Use **Security > Report a vulnerability** in this repository. Please do not open a public issue.
