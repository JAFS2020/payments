# Decisions

Each one says what we gave up, because every choice costs something.

## 1. The rules run in the browser

**Problem.** A free server sleeps, and the first visitor waits or finds it down.
**Decision.** The C# core runs in the page with Blazor WebAssembly. The API uses the same core and stays in the repository, tested.
**Cost.** The first visit downloads about 3 MB. The next ones open from the device.

## 2. A service worker answers the requests

**Problem.** Calling C# directly hides the API that we want to show.
**Decision.** The page uses `fetch`, and the service worker hands the request to the C# router.
**Cost.** One more moving part. If the browser does not allow it, the page calls the router directly.

## 3. One contract, two implementations

**Problem.** A simulation drifts from the real thing without anyone noticing.
**Decision.** One abstract test class runs against both.
**Cost.** Both must change together. It already paid off: it found an incomplete request that gave `500` in one and `400` in the other.

## 4. Standard cryptography of the platform

**Problem.** Offline payments wait on a device that someone could steal or edit.
**Decision.** AES-256-GCM hides, ECDSA P-256 signs, and a chain of SHA-256 reveals gaps. The keys cannot be exported. Nothing is invented here.
**Cost.** If the browser data is deleted, the waiting payments are lost with the keys.

## 5. Undo instead of a dialog

**Problem.** People accept "Are you sure?" without reading.
**Decision.** A refund waits four seconds before it leaves.
**Cost.** Four seconds.

## 6. The log keeps its last fingerprint apart

**Problem.** A chain does not stop someone who rewrites all of it.
**Decision.** The check compares the end of the chain with a copy kept apart.
**Cost.** In production that copy belongs in another system. Here both are in the browser, so this demonstrates the check and does not protect from the owner of the browser.
