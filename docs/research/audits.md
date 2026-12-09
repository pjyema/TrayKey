# What the audits found, and what they taught

The code and the repository were audited several times: by the analyzers, for dead code and duplication, for the workflows and the
history, and before going public. Every finding was either fixed or kept with a reason. Nothing is suppressed in code: there is no
`#pragma warning disable` and no `SuppressMessage` in `src` or `tests`.

## Analyzers as gates

The build runs the SDK's `latest-recommended` analyzers with warnings as errors. Stricter rules were judged with a throwaway build at
`latest-all` with warnings not fatal, reading every finding in `src`. **A rule becomes a gate only when `src` is clean of it and it has no
false positive.**

- **CA2216 found a real leak.** A drawing surface held a memory DC and a DIB and freed them only in `Dispose(true)`. An abandoned surface was
  finalized and gave nothing back: 200 abandoned surfaces left 400 GDI objects. The handles now go on both paths, and the rule is a gate. In
  practice every surface was disposed with its form, so the leak was latent.
- **CA1062** (null arguments on public members) is a gate for `src`.
- **Kept, with reasons:**

  | Rule | Why it stays off |
  |---|---|
  | CA2213, CA2000 | WinForms' ownership through `Controls` and menus is invisible to them: child controls go with their form, and a menu owns its items. Each field was checked |
  | CA2007 | The tray's awaits must resume on the UI thread, and the CLI has no synchronisation context |
  | CA1031 | Each `catch (Exception)` is a boundary that must not take the app down: a device, a Windows API, a file that will not decode |
  | CA1003 | It predates .NET 5's `EventHandler<T>` for any `T` |
  | CA5394 | `System.Random` is used only for bootstrap statistics and test noise |

- **Test names are sentences** (`Given_When_Then`, shown by xUnit as written), so CA1707 and CA1711 are off for `tests/` only.

## Dead code and duplication

- **A textual scan for declarations named once** stood in for Roslynator while the machine blocked it. When Roslynator could run, it found
  seven more dead members.
- **Roslynator always lists about 33 members that are not dead.** They are positional records' constructors made with a target-typed `new`,
  test methods reached through `MemberData`, and JSON report properties. That list is the tool's blind spot, not work.
- **`jscpd` (10 lines, 80 tokens) found four clones.** They became a shared pointer-state type, a shared ONNX scoring step and a shared
  snapshot stage. There are none now.
- **Complexity was split where a method mixed jobs, and kept where size is a table or a layout.** `LiveAnalyzer.Analyze` went from a
  complexity of 74 to 32 by naming its four parts (idle, key, tempo, pacing). Parsers, state machines and the panel's constructor (its layout)
  stay long on purpose.
- **Coverage is a number, not a gate.** It is above 90 % in Core, KeyDetection and TempoDetection. Audio is mostly hardware and Tray mostly
  windows.

## A planted DLL beside a portable copy

`[DefaultDllImportSearchPaths(System32)]` keeps a planted `dwmapi.dll` out of a framework-dependent build. It does **not** protect a
self-contained one. The host lists the app's own folder in `NATIVE_DLL_SEARCH_DIRECTORIES`, and the runtime probes those folders before it
applies the attribute. This was tested by planting a stand-in library.

So the tray loads its own system DLLs by full System32 path through a resolver. The imports inside WinForms, System.Drawing and NAudio cannot
be redirected that way. For those, the defence is unzipping the portable copy into a folder of its own, which Windows' *Extract All* does by
default and the README asks for.

## Workflows

- **Every action is pinned to a full commit SHA**, with the version in a comment. Dependabot keeps them current.
- **The release workflow uses no cache.** zizmor flagged cache poisoning in the workflow that builds what people download. A release takes a
  few minutes longer.
- **Least privilege.** The top-level token is read-only, and only the job that drafts a release can write. Every checkout uses
  `persist-credentials: false`, and every job has a timeout.
- **Dependabot waits a week** before proposing a release, and groups its updates.

## The repository

- **The history was scanned for secrets** (tokens, keys, long hex and base64 strings). Every hit was a SHA-256 pin or a NuGet content hash.
- **A guard fails the build if model weights, audio, plans or the maintainer's changelog are tracked** (`tools/check-tracked-files.ps1`).
- **Line endings are LF**, enforced by `.gitattributes`.

## Drawing details that cost time to find

- **A window that does not scale with DPI is cropped.** At 200 % the fonts doubled inside a window that did not, and the panel showed its
  top-left quarter. A `SuspendLayout()` / `ResumeLayout(false)` pair around the constructor is what makes WinForms do the initial scale.
- **GDI+'s default `DrawImage` blends the first row and column** with what lies outside the source, which left a dark line along an edge.
  Nearest-neighbour interpolation with a half-pixel offset removes it.
- **`TextRenderer` writes no alpha into a bitmap that has some**, so a layer holding text is made opaque before it is copied.
- **`PixelOffsetMode.Half` moved a shape's outline by half a pixel** against the same shape drawn at rest. Shapes are filled with the default
  offset.
- **A Fluent glyph may be only one layer of an icon.** The pin glyph U+E842 is the fill alone, with no needle, in both Segoe Fluent Icons
  and Segoe MDL2 Assets. The pin draws it under U+E840.

## Before going public

- **Read each public claim against the code.** `SECURITY.md` once overstated what touched the network and missed what the app writes and
  where. The texts named three models where four ship.
- **Wording true only while the repository was private** (a sign-in to fetch the models, "once public") was rewritten.
- **The model releases must be re-creatable from the documents.** `tools/models/` has the release notes and the commands for each one.
- **Plans, prompts and other working notes are ignored, and the guard above fails if one is tracked.**
