# Security

TrayKey runs on your PC alone. It makes no network calls, opens no ports (ONNX Runtime's own telemetry is switched off at
start, and `TrayKey.exe --self-test` checks that the process holds no socket), and needs no administrator
rights. The one exception is the optional update checker, described next, which exists only if you tick it in the installer. Building it needs no network beyond `models/fetch-models.ps1`, which a developer runs by hand and which checks
every file against a pinned SHA-256. The dataset scripts in `tools/datasets/` are developer tools a person runs by hand; the app does not use them. The project's website is a separate
repository with its own tooling and plays no part in the app or its releases.

**The update checker** is `TrayKey.Updates.dll`, an optional part: the installer offers it as a box that is not ticked, and the portable ZIP
never contains it. The tray does not reference it; it loads the file by its full path from its own folder only if it is there, so without it the app
has no update menu item or setting and no network code, and a test fails if any networking API (`System.Net`, sockets, WinHTTP and the like) appears
outside that project. With it, the app makes one HTTPS `GET` to `https://api.github.com/repos/pjyema/TrayKey/releases/latest`: about a minute
after it starts and then at most once in 24 hours (when *Check for updates automatically* is on), or when you choose *Check for updates…*. Exactly what
is sent: the request itself, with a `User-Agent` of `TrayKey/<version>` and an `Accept` header, and nothing else: no credentials, no cookies, no
identifier of you or your PC, no settings, no track titles. GitHub, like any web server, sees the IP address the request comes from. The reply is read
only up to 256 KB, within 10 seconds, with no redirect followed, and any failure is "could not check". Nothing in the reply is trusted as an address:
the release page the app can open is built from the release's tag and must be under `github.com/pjyema/TrayKey/releases`. The checker is loaded from the
app's own folder like the rest of the app, so the advice about unzipping into a folder of your own applies to it too.

**Installing an update** is the same optional part doing two more things, and only when you choose *Install update*; nothing is downloaded before that,
and nothing is installed without it. It makes two more `GET`s, for `SHA256SUMS.txt` and then the setup program of that release, each built from the
release's tag (`github.com/pjyema/TrayKey/releases/download/<tag>/<file>`) and sent with the same `User-Agent` and nothing else. GitHub answers these with
a redirect to its own file host, so the downloader follows redirects itself, three at most, and only to `release-assets.githubusercontent.com`,
`objects.githubusercontent.com` or back to the same release file, over https on the usual port; any other address ends the download. The list is read up
to 4 KB, the setup up to the size the release states and never past 256 MB, each with a 15-second wait for GitHub to answer and a 30-second limit
without a byte arriving. The setup is written under `%LOCALAPPDATA%\TrayKey\updates` and is kept only if its SHA-256 is the one `SHA256SUMS.txt` lists for
it and, when GitHub's reply listed one, the same as that; otherwise it is deleted and nothing is run. A release without that list is not installed.
Once it checks out the app takes its hash again from the open file just before it starts it, and starts it only from that folder, with Inno
Setup's silent switches and `/UPDATEDBYAPP`, which only the app passes; the app then closes so that Setup can replace it in place, and Setup starts the new
version. **The limit of this check:** both values come from GitHub, so it catches a damaged, cut short or swapped download, not a release published from a
compromised account; the update is not signed. The app's own releases are not code-signed either, so the same advice as below applies: the
attestation of each release is the stronger proof.

**To report a vulnerability**, please do not open a public issue. Use GitHub's private
[**Report a vulnerability**](../../security/advisories/new) form on this repository, or contact the maintainer
through their GitHub profile.

Worth knowing when you assess a report:

- The release is not code-signed (a free project, given away). Download it from this repository's
  Releases page and compare it with `SHA256SUMS.txt`. Each release also carries a build-provenance attestation
  (`gh attestation verify <file> -R pjyema/TrayKey`).
- Unzip the portable copy into a folder of its own: a self-contained .NET app looks in its own folder first
  for some DLLs, so a planted DLL beside it could be loaded. The app itself loads its Windows DLLs by full
  System32 path (`docs/research/audits.md`, "A planted DLL beside a portable copy").
- What the app writes: settings and a small log (no song titles) in `%LOCALAPPDATA%\TrayKey`; start with Windows is the
  current user's Run entry. The installer
  adds a Start menu entry (and a desktop icon if asked) and the "Open with" keys under the user's own
  `Software\Classes`; the uninstaller removes them. An update writes its setup where the section on the update checker says. Nothing else
  is written outside the app's folder, bar the songs you tag:
- **Tags in your own songs** are written only when you press *Write tags* in the folder window (*Analyse a folder…*), and only a key and a
  BPM, into MP3, FLAC, Ogg Vorbis, Opus and M4A files. A song is never edited where it lies: it is copied beside itself
  (`~traykey-….tmp`), the copy is tagged, the app compares the two files' structure itself, and only a copy whose audio and other tags are
  unchanged takes the original's place, which is kept as `….traykey-backup` until the swap is done. A stopped write can leave one of those
  two files behind, never a damaged song. A song that is a link is followed, so the file it names is the one replaced. The files are read by
  TagLibSharp, so a crafted song reaches that library as soon as its folder is opened.
- If the app hits an error it cannot recover from, it starts itself again once; a copy that fails again within ten minutes of
  starting is not restarted.
- Only Windows' own libraries are loaded from outside the app's folder, each by its full System32 path; the key, chord and beat models are loaded only
  if their SHA-256 is the pinned one (a file planted beside or above the app is ignored); the installer's upgrade deletes only the files an
  earlier install listed; and the repository's CI runs with read-only permissions and pinned actions.
- **The microphone** is opened only while the person has its switch on: never at start, never by a developer flag, and not remembered across
  starts. What it hears is analysed in memory and never recorded, stored, logged or sent (only levels, never audio, reach the diagnostics), and
  Windows shows its own microphone icon while it is open. If Windows' privacy settings refuse it, the app says so and does not retry on its own.
- **Developer flags.** `TrayKey.exe --self-test` writes nothing and opens no device. `--snapshots`, `--motion` and `--opening` show windows on
  screen and write PNGs (and `--opening` takes pictures of the screen around the app's own windows) into the folder they are given; none of
  them opens a microphone or the network. `--update-from <folder>` is read only by a beta build (a release ignores it) and makes the app read an update
  from that folder, with the same window, checksum check and hand-off, instead of asking GitHub; it opens no network either. The console tool `traykey --mic` and the microphone tests (`MicrophoneCaptureTests`, off unless
  `TRAYKEY_MICROPHONE_TESTS=1`) are the only developer paths that open the microphone, and they do so only when run.
