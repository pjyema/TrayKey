# Releasing

How a version of TrayKey is made and published. A release is a tag: the `Release` workflow builds everything from it and creates a **draft**;
a person reads the draft and publishes it. Nothing is signed (a free project, given away): Windows' SmartScreen prompt is expected.

## Before the tag

1. **Everything is merged and green.** `master` is up to date, CI has passed on it, and the gate of [`CONTRIBUTING.md`](../CONTRIBUTING.md)
   (`pwsh tools/check-all.ps1`, without `-Quick`) passes on a fresh clone.
2. **Detection still describes the release.** The two corpora run against the committed baselines in `docs/eval/` (`--eval --compare`); a change that
   was not about detection gives identical readings.
3. **The version.** `Directory.Build.props` `<Version>`; `dotnet restore --force-evaluate` rewrites the project version ranges in every
   `packages.lock.json`. There is no changelog in the repository: the release page carries the notes (After the tag, step 2).
4. **The pictures** in `README.md` are remade with `TrayKey.exe --snapshots` in English and looked at one by one.
5. **The runtime.** A self-contained app carries the .NET runtime, so its security fixes ship only by rebuilding: check the latest 10.0 patch
   (`https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json`) against `dotnet --list-sdks` and install a newer SDK first if
   there is one.
6. **The installer, as built.** `pwsh tools/installer/run-installer.ps1 -Setup artifacts/release/TrayKey-<version>-setup.exe -Language english,spanish -Scenario All`
   walks the release build's first install, update and uninstall, looks at every page and proves the registry keys, shortcuts and settings folder are put back; the pictures it writes are looked at.
   Then, on a Windows that has never had Visual Studio or any app's runtime (Windows Sandbox: `pwsh tools/release/test-in-sandbox.ps1`), the
   installer and the ZIP are run once each and the key must appear: the building machine and the runner have the Visual C++ runtime installed, so a
   file the app needs but does not carry fails only there (1.0.0 did not start in the Sandbox).
7. **The update, from the app**, when the change touches any of it (the update window, `UpdateController`, `src/TrayKey.Updates`, `installer/TrayKey.iss`):
   the whole chain, from the window to Setup to the relaunch, is tried only in Windows Sandbox, with two betas of the commit to be tagged
   ([The update, from the app](#the-update-from-the-app) below).
8. **The hand checks** in [`TESTING.md`](TESTING.md) that a change touched, on a real machine, and the rows added since the last release
   (for 1.0.0, the first release: all of them).

## The tag

```powershell
git tag -a v<version> -m "TrayKey <version>" <merge commit>
git push origin v<version>
```

The workflow restores, builds, runs the tests twice, publishes, runs `TrayKey.exe --self-test` on the unpacked build, makes the portable ZIP and
the installer (Inno Setup, pinned by hash) and `SHA256SUMS.txt`, and creates a draft release with all three. A pull request that touches the
packaging (`installer/`, `tools/release/`, the workflow, the notices or `Directory.Build.props`) builds the same files without releasing, so a broken
release is found before the tag.

## After the tag

1. Download the draft's assets into a **new, empty folder**, check `SHA256SUMS.txt` against all three files (the ZIP, the installer and `TrayKey-<version>-source.zip`), unpack the ZIP into another new folder and
   run `TrayKey.exe --self-test`: every step must pass, including "network: no sockets". The ZIP's `LICENSE.txt` starts "GNU GENERAL PUBLIC LICENSE" and
   `LICENSE-EXCEPTION.txt` is beside it; the source ZIP opens and holds the tag's tracked files. `SHA256SUMS.txt` lists the installer as
   `TrayKey-<version>-setup.exe`, exactly: that line is what an update checks the download against, and the app refuses a release without it.
2. Write the draft's notes by hand above its checksums: what someone using the app would notice, and a short note on upgrading if
   settings or behaviour change.
3. Publish: `gh release edit v<version> --draft=false --latest`.

## The update, from the app

*Install update* downloads the setup, checks it against `SHA256SUMS.txt`, starts it with `/UPDATEDBYAPP` and quits; Setup waits for the app, installs and
starts the new version. The fakes in the gate cover each step, and only Windows Sandbox (a disposable Windows with no network) covers the chain,
without touching the installed copy on a developer machine and without publishing a release. A release build cannot be pointed at a folder, so the
test uses two **betas** of the commit to be tagged: `TrayKey.exe --update-from <folder>` is read only by a build whose version has a pre-release
part (`AppVersion.IsBeta`), and makes it read the newest `TrayKey-<version>-setup.exe` and `SHA256SUMS.txt` in the folder, through the same window,
download check, hand-off and relaunch.

1. **Two builds, from a throwaway worktree, never committed.** For each of `1.1.0-beta.1` and `1.1.0-beta.2`: `git worktree add --detach <folder> <commit>`;
   in that folder only, set `<Version>` in `Directory.Build.props`, copy this folder's `models\` in (so the build asks the network for nothing), run
   `dotnet restore --force-evaluate`, then `pwsh tools/release/build-release.ps1 -OutDir <out>\beta1` (or `beta2`). Remove the worktrees afterwards
   (`git worktree remove --force <folder>`). The installer needs Inno Setup 7 and the build needs Visual Studio's C++ redistributable, as for a release.
2. **The folder the Sandbox sees:** `artifacts/update-test/` holds beta.1's `TrayKey-1.1.0-beta.1-setup.exe` (and its ZIP, for the portable copy), and
   `artifacts/update-test/next/` holds beta.2's `TrayKey-1.1.0-beta.2-setup.exe` and beta.2's `SHA256SUMS.txt`.
3. `pwsh tools/release/test-in-sandbox.ps1 -Folder artifacts/update-test`, then rows 176-183 of [`TESTING.md`](TESTING.md) (a tampered list of sums, a
   cancel, a stopped download, *Later* and *Skip*, an install folder with a space, a copy Setup did not install, what Windows shows). Record the run in the
   log there.

Never run a built setup with `/UPDATEDBYAPP`, or start a built tray, on a developer machine (see below): the Sandbox is where it is allowed.

## Immutable releases

Turn on *Enable release immutability* in the repository's Settings (General) **before the release that first ships the updater**; it applies to releases
published after that. From then on a published release's tag and files can no longer be changed, replaced or deleted, which is what lets an update trust
a release's `SHA256SUMS.txt` and setup: only the project could publish them, and nobody can swap them afterwards. It also means a mistake in a published
release is fixed by the next version, not by replacing a file, so the draft is read in full before it is published (*After the tag*, step 1): that is the
last chance. The release's notes can still be edited.

## Building by hand

The installer has two optional parts, the song analyser and the update checker, a tick box among the options (`installer/TrayKey.iss`: the task `analyser`; the chord model's `traykey-chords*` files and the *Open with*
registry entries are tagged `Tasks: analyser`). The staged folder, and so the ZIP, always holds everything, and `TrayKey.files` lists every staged file whatever an
install took, so an upgrade removes the optional files of an earlier install before it writes the ticked ones. To check a change to it, run the setup silently into a throwaway
folder with `/DIR=<folder> /VERYSILENT /TASKS=""` (no chord model, no registry entries) and again with `/TASKS=analyser`, then uninstall it
(`unins000.exe /VERYSILENT`) and look for leftovers; never against the real AppId on a machine with the app installed.

The **update checker** is the other box (the task `updates`, not ticked by default): `TrayKey.Updates.dll`, the optional assembly the tray loads by path (the only code that can reach the network).
`build-release.ps1` publishes it apart into `staging\optional`, so it is never in the app folder or the ZIP (the script refuses a build where it is), passes it to the installer as `/DUpdatesDll`, lists it in
`TrayKey.files` so an upgrade removes an earlier install's copy, and runs `--self-test` a second time with the DLL beside the exe (it must load, and "network: no sockets" must still pass). The installer
installs the file only with the box, and a silent update that names no tasks keeps what the earlier install chose. To check a change to it: `/TASKS=""` (no DLL), then `/TASKS=updates` (the DLL is there) and `/TASKS=analyser`
(it is not), an upgrade over an install that had it, then uninstall and look for leftovers; as above, with `tools/installer/run-installer.ps1` (`-Tasks updates`, `-BaseArgs`, `-SilentUpgrade`) on a machine with the app installed.

**`/UPDATEDBYAPP`** is the switch the app passes when the person asks it to install an update: it starts the downloaded setup with `/SILENT` and that
switch, then quits. Only the app passes it, because it changes what Setup does in ways only that moment needs: `InitializeSetup` waits up to 30 s for
the app's mutex (in a silent run `AppMutex` would answer its own box with Cancel at once, and the app is still closing), a `[Run]` entry starts the new
version once it is in, and `DeinitializeSetup` starts the old copy again if the update did not finish (Setup still runs it after `InitializeSetup` said
no). The wizard, a person's own silent run and a winget upgrade never pass it, so for them nothing changes. Never run a built setup with it on a
developer machine: the relaunch starts the tray, which rewrites the Start-with-Windows entry. It is tried end to end only in Windows Sandbox, and
`run-installer.ps1` runs without it.

`pwsh tools/release/build-release.ps1 [-OutDir <folder>] [-SkipInstaller]` makes the same files on a developer machine (Inno Setup 7 is needed for the
installer; see [`SETUP.md`](SETUP.md)). To test a build before a release, use a throwaway `git worktree` with a temporary version, and do not start the
built tray: it rewrites the Start-with-Windows entry to the build's path. `--self-test` is the check.

To change the installer, `pwsh tools/installer/compile-installer.ps1` compiles it in seconds from the folder `build-release.ps1 -SkipInstaller` stages. `pwsh tools/installer/run-installer.ps1`
then walks its first install, update and uninstall in English and Spanish, saves a picture of every page, and puts back the registry keys and shortcuts it touched, so it is safe on a machine with the app installed.
