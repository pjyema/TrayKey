# TrayKey.Updates

The optional update checker, and the only project that may reach the network. The tray does not reference it: it loads `TrayKey.Updates.dll` by path from its own
folder, if the installer's *Update checker* box put it there, and talks to it through `IUpdateChecker` in Core.

- `UpdateChecker` - one HTTPS GET to `https://api.github.com/repos/pjyema/TrayKey/releases/latest` with the BCL's `HttpClient` and `System.Text.Json`: no credentials, no
  cookies, no redirect, a `User-Agent` of `TrayKey/<version>` and nothing else that identifies anyone, a 10 s limit and a 256 KB cap on the reply. It answers a newer release, up to
  date, or could not check, and never throws.
- `LatestRelease` - reads the reply: the tag (a SemVer, so `1.0.0-beta.12` sorts before `1.0.0`), the notes, and the installer and `SHA256SUMS.txt` entries with their sizes and the `sha256:` digest GitHub lists for each (none if absent or malformed); nothing downloads them yet.
  Core already holds the contract for that (`IUpdateDownloader`) and the rules it will use: `ReleaseLinks.IsAssetRedirect` and `ChecksumList`.
  Every address it returns is built from the tag by `ReleaseLinks` (Core), never copied from the reply.

Tests use JSON fixtures and a fake `HttpMessageHandler` (`tests/TrayKey.Tests/Updates`), never GitHub.
