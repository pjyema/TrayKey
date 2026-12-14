# TrayKey.Updates

The optional update checker and downloader, and the only project that may reach the network. The tray does not reference it: it loads `TrayKey.Updates.dll` by path from its own
folder, if the installer's *Update checker* box put it there, and talks to it through `IUpdateChecker` and `IUpdateDownloader` in Core.

- `UpdateChecker` - one HTTPS GET to `https://api.github.com/repos/pjyema/TrayKey/releases/latest` with the BCL's `HttpClient` and `System.Text.Json`: no credentials, no
  cookies, no redirect, a `User-Agent` of `TrayKey/<version>` and nothing else that identifies anyone, a 10 s limit and a 256 KB cap on the reply. It answers a newer release, up to
  date, or could not check, and never throws.
- `LatestRelease` - reads the reply: the tag (a SemVer, so `1.0.0-beta.12` sorts before `1.0.0`), the notes, and the installer and `SHA256SUMS.txt` entries with their sizes and the `sha256:` digest GitHub lists for each (none if absent or malformed).
  Every address it returns is built from the tag by `ReleaseLinks` (Core), never copied from the reply.
- `UpdateDownloader` - runs only when the person has chosen to install (`IUpdateDownloader`; it is made with the running version, which goes into the same `User-Agent`). It fetches
  `SHA256SUMS.txt` (4 KB at most), then the setup to `<folder>\TrayKey-<version>-setup.exe.partial`, hashing it as it is written, and renames it only when it is exactly the
  size the release states (256 MB at most) and its SHA-256 is the sums line's and, when GitHub listed one, the digest's. `AllowAutoRedirect` stays off: it follows at most three
  redirects itself, each to `ReleaseLinks.IsAssetRedirect` or back to the same release file, with no `Authorization` and no cookies on any hop. Limits: 15 s for headers on each
  hop, 30 s without a byte; none on the whole download. One handler per download, closed after it. Every failure (including a cancel) is a `DownloadOutcome`, never an exception, and
  leaves no `.partial`. The file is not held open after it returns: whoever starts it should hash it again from a handle it holds (the hand-off in the tray).

Tests use JSON fixtures and a fake `HttpMessageHandler` (`tests/TrayKey.Tests/Updates`), never GitHub. The one test that does reach it, `UpdateDownloaderLiveTests`, is explicit: it is
skipped in every run unless asked for with `dotnet test --project tests/TrayKey.Tests --explicit only`, and it downloads the latest release's setup (about 53 MB) into a temporary folder.
