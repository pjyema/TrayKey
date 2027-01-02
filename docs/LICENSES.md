# LICENSES.md — dependency licences and what they mean for this project

**Last read in full: 2026-11-26**; entries added later carry their own dates. Every licence below was read from a primary source
(the `.nuspec` inside the package, the repository's `LICENSE` file, or the GitHub
API's SPDX identifier) rather than from documentation prose.

**Nothing here is legal advice.** It is an engineer's audit, recorded so that the
reasoning is auditable and so that a lawyer — or a future maintainer — can check it.

**The maintainer's decision:** this is a personal project that goes public as free
open source. Licensing is not a blocker: model weights may ship in releases, including
non-commercial ones, as long as each travels with its licence file and provenance. The code is
**GPL-3.0-or-later** (§1), and "non-commercial" is not a term of the code. It is the maintainer's
intent: TrayKey is given away, never sold by its maintainer, not signed, not in a store. The code may be
used for any purpose, commercial included; only madmom's model files may not be used commercially, and a copy
without them (delete them from `models\`, or leave them out with the `-Skip*` switches) has no such limit, and shows the same keys. Each file keeps its own licence. Details in §3 and §3a.

---

## 1. Licence of this project: **GPL-3.0-or-later**

Decided 2026-11-26. The copyright holder is "TrayKey contributors", and no one outside the maintainer
has contributed, so the maintainer could relicense alone. The public repository starts under the GPL.

**Why GPL-3.0-or-later, and not another.**

- Not GPLv2: Apache-2.0 code ships inside ONNX Runtime and the .NET runtime, and GPLv2 is incompatible with
  Apache-2.0 (FSF licence list); it has no patent licence and no way to add permissions, and the runtime ships
  with the exe.
- Not AGPLv3: its §13 (source for a modified version that users reach over a network) never applies to an
  offline desktop app and would only deter reuse.
- "Or later", as the FSF recommends, so the code stays combinable with future GPL projects. The SPDX id is
  `GPL-3.0-or-later`. The maintainer, as sole holder, can still relicense their own code later.

**Compatibility of what the code is built on.** MIT, BSD-2-Clause and BSD-3-Clause are compatible with the GPL
(FSF licence list), and Apache-2.0 is compatible with GPLv3. Their notices travel with the code as before
(`THIRD-PARTY-NOTICES.txt`). The Windows SDK projection is proprietary: the GPL needs the copyright holder's
additional permission to combine with it, which permission 1 below gives.

**Two additional permissions under GPLv3 §7** (`LICENSE-EXCEPTION.txt`; a recipient may remove either):

1. Combining with `Microsoft.Windows.SDK.NET.dll`, whose source the Corresponding Source does not include.
2. Conveying the program together with the model files, which are separate works under their own licences
   and are not covered by the GPL. This does not change those licences: madmom's networks stay CC BY-NC-SA 4.0.

Nothing else is added under §7. The licence covers copyright, not the name: the README asks that a changed
copy go by another name (GPLv3 §5(a) already makes it say it was changed).

**Model files are separate works (an aggregate), in the same release.** madmom's networks (CC BY-NC-SA 4.0) cannot
be put under the GPL, and no licence, the GPL included, is listed as compatible with BY-NC-SA 4.0. They stay
anyway, because the beat light needs them, the key network is the fallback when TrayKey's own
is missing, and a separate download makes the default app worse for no legal gain. The reasons we read them as separate works: they are separate files in `models\` with their own
licence file; the app loads them as data; they are fetched and hosted apart (a prerelease each); and
they are optional at every level (`-SkipMadmom`, `-SkipBeats`; without them the key and the chords are the same, as they
come from TrayKey's own networks, and there is no beat). The GPL does not reach separate and
independent works put on the same medium (GPLv3 §5, last paragraph; FAQ `MereAggregation`). Even read as part of the program, their source in the
preferred form is public (`madmom_models` `7e3dc1b`, pinned) and our exporters are in `tools/models/`. The
converted files stay CC BY-NC-SA 4.0, and the C# that runs them is not an adaptation of the weights.

**Corresponding source.** Each release adds `TrayKey-<version>-source.zip` (the tracked files of the tag, which
include the build scripts and the installer script), listed in `SHA256SUMS.txt` and attested like the other
downloads; the release's `README.txt` says where each bundled library's source is (`THIRD-PARTY-NOTICES.txt`
names every upstream). The self-contained .NET runtime ships with the app, so it is not a System Library
under GPLv3 §1 (FAQ `WindowsRuntimeAndGPL`); it is MIT, and its source is pointed to. Settings shows the
Appropriate Legal Notices (the licence, no warranty) beside its *Licences and credits* link.

**Contributions** come in under the same licence (inbound = outbound, no CLA); a later relicensing would then
need every contributor.

### Open questions for a lawyer

This is an engineer's reading of the licence texts, not legal advice. The points to check first:

1. Whether model weights and their converted graphs are separate works from the program that loads them, in the
   maintainer's jurisdiction, and whether permission 2 is worded so that it helps rather than muddies.
2. Microsoft's Windows SDK terms (sections 2.a.ii and 2.a.iii and the "Excluded License" definition; the RTF at
   `https://aka.ms/WinSDKLicenseURL` could only be read through a summary): that shipping the unmodified
   projection DLL beside GPL code, with permission 1, does not make it subject to an Excluded License.
3. Whether pointing to the upstream servers for the bundled MIT and BSD libraries' source meets GPLv3 §6(d) for as
   long as a release is offered, or whether their source archives should be attached too.
4. Whether a holder named "TrayKey contributors" is a sufficient copyright notice, and the status of the
   AI-written parts of the code.
5. Whether CC BY-NC-SA files in a free download beside GPL code count as non-commercial distribution of those
   files under Creative Commons' definition (it is given away).
6. The Visual C++ runtime's four DLLs (§2): that Visual Studio's Distributable Code terms (read only through Microsoft's
   redistribution list, not the licence's own clauses) allow them beside GPL code built on GitHub's runner, and that their
   "Excluded License" condition is met because the GPL does not cover them, or whether a third permission belongs in
   `LICENSE-EXCEPTION.txt`.

---

## 2. Shipped dependencies (things that end up on a user's machine)

| Dependency | Version | Licence | SPDX | How the licence was verified |
|---|---|---|---|---|
| .NET 10 runtime (`Microsoft.WindowsDesktop.App`) | 10.0.x LTS | MIT | `MIT` | Microsoft's published runtime licence |
| NAudio (`NAudio.Core`, `NAudio.Wasapi`) | 3.3.0 | MIT | `MIT` | `<license type="expression">MIT</license>` in `NAudio.nuspec` inside `naudio.3.3.0.nupkg`; GitHub API `license.spdx_id = MIT` |
| NVorbis | 0.10.5 | MIT | `MIT` | `LICENSE` file inside `nvorbis.0.10.5.nupkg` is the MIT text (Copyright (c) 2020 Andrew Ward); decodes Ogg Vorbis, which Windows does not reliably ship |
| Concentus (`Concentus`), Concentus.OggFile | 2.2.3, 1.0.7 | BSD 3-clause (Opus licence); MIT | `BSD-3-Clause`, `MIT` | `LICENSE` in `concentus.2.2.3.nupkg` is the Opus BSD text; `<license type="expression">MIT</license>` in the Concentus.OggFile nuspec; decode Opus, which Windows does not reliably ship |
| TagLibSharp | 2.3.0 | LGPL 2.1 only | `LGPL-2.1-only` | `<license type="expression">LGPL-2.1-only</license>` in the nuspec inside `taglibsharp.2.3.0.nupkg`; GPL-3.0-or-later compatible through §3 of the LGPL 2.1; used unmodified as its own DLL, no dependencies, no network code; reads and writes the key and BPM tags |
| ONNX Runtime (`Microsoft.ML.OnnxRuntime`, `.Managed`) | 1.30.0 | MIT | `MIT` | GitHub API `license.spdx_id = MIT` on `microsoft/onnxruntime`; the `LICENSE` file inside the package is the MIT text |
| `System.Numerics.Tensors` (transitive, via ONNX Runtime.Managed) | 9.0.0 | MIT | `MIT` | `<license type="expression">MIT</license>` in the package `.nuspec` |
| C#/WinRT runtime (`WinRT.Runtime.dll`, added by the SDK for the Windows TFM) | with SDK 10.0.404 | MIT | `MIT` | `microsoft/CsWinRT` licence (2026-09-25) |
| Windows SDK projection (`Microsoft.Windows.SDK.NET.dll`, from `Microsoft.Windows.SDK.NET.Ref` 10.0.19041.57) | 10.0.19041.57 | Microsoft Software License Terms for the Windows SDK | none | The package's `licenseUrl` (`https://aka.ms/WinSDKLicenseURL`); Microsoft's maintainers say it uses the Windows SDK NuGet packages' terms (`microsoft/WindowsAppSDK` discussion 4368, 2026-09-25). The .NET SDK adds it to every app that targets a Windows version, which is the use it is distributed for. Confidence: **Medium** |
| Microsoft Visual C++ runtime (`vcruntime140.dll`, `vcruntime140_1.dll`, `msvcp140.dll`, `msvcp140_1.dll`; added 2026-12-10) | 14.x, from the building machine's Visual Studio (`tools/release/build-release.ps1` logs it) | Visual Studio's Distributable Code | none | ONNX Runtime's `onnxruntime.dll` imports them (read from its PE import table), and a fresh Windows (Windows Sandbox) has none: 1.0.0 did not start there. Microsoft's redistribution list (`learn.microsoft.com/visualstudio/releases/vs18/redistribution`, "Visual C++ Runtime Files") lets the files under `VC\redist` be copied with a program, unmodified, under Visual Studio's licence terms; the runtime's own end-user licence (*Visual C++ V14 Redistributable and Runtime*, 2025-10-01) gives no right to redistribute, so the right is the Visual Studio licence's (Community is free for an individual). Microsoft documents app-local deployment and prefers the central package because it then cannot service the copy. Our code does not link to them; ONNX Runtime (MIT) does. Under GPLv3 §1 a compiler's runtime library is a System Library (FSF FAQ `WindowsRuntimeAndGPL`), so its source is not part of the Corresponding Source. Confidence: **Medium**; see the open questions in §1 |
| WDL resampler (vendored *inside* NAudio.Core as `NAudio.Dsp.WdlResampler`) | n/a | covered by NAudio's MIT | `MIT` | Ships as part of the NAudio MIT package; **see the note below** |
| `skey.onnx` model weights | `aaatmy/skey-onnx`, card updated 2026-09-17 | MIT at the pinned commit; since 2026-10-27 Deezer says **non-commercial research only** | none: in no release | Fetched by `fetch-models.ps1` to compare detectors; in releases up to 1.1.0. See §3 |
| `traykey-key.onnx` (TrayKey's own key networks) | made by `tools/models/train-key`, pinned by hash in `fetch-models.ps1` | GPL-3.0-or-later; one of its spectrograms is nnAudio's, MIT | `GPL-3.0-or-later AND MIT` | Ours; nnAudio's licence text is in `models\traykey-key-LICENSE`; see §3b |
| `traykey-chords.onnx`, `traykey-chords-crf.json` (TrayKey's own chord network and what its CRF charges; for the song analysis window) | made by `tools/models/train-chords`, pinned by hash in `fetch-models.ps1` | GPL-3.0-or-later | `GPL-3.0-or-later` | Ours; `models\traykey-chords-LICENSE` credits the corpora it learned from; see §3c |
| `madmom-key.onnx` (madmom's 2018 key network, converted to ONNX) | `madmom_models` `7e3dc1b`, pinned by hash in `fetch-models.ps1` | CC BY-NC-SA 4.0 (**non-commercial**) | `CC-BY-NC-SA-4.0` | madmom_models' own licence file, shipped as `models\madmom-LICENSE`; see §3a. Those files may not be used commercially |
| Beat tracking code (`BeatFrontEnd`, `LstmNetwork`, `BeatDbn`, `MadmomBeatFollower` in `TrayKey.TempoDetection`) | n/a | BSD (2 clauses), madmom's source licence | `BSD-2-Clause` | madmom's `LICENSE` file ("Source code files"); see §3a for why it applies. Its text is in `THIRD-PARTY-NOTICES.txt` |
| `madmom-chords-frontend.onnx`, `madmom-chords.onnx` and `madmom-chords-crf.json` (madmom's 2016 chord network, converted to ONNX) | `madmom_models` `7e3dc1b`, pinned by hash in `fetch-models.ps1` | CC BY-NC-SA 4.0 (**non-commercial**) | none: in no release after 1.1.0 | Fetched by `fetch-models.ps1` to compare chord models; see §3a |
| `madmom-beats.json` (madmom's 2016 online beat networks, re-laid out as JSON) | `madmom_models` `7e3dc1b`, pinned by hash in `fetch-models.ps1` | CC BY-NC-SA 4.0 (**non-commercial**) | `CC-BY-NC-SA-4.0` | madmom_models' own licence file, shipped as `models\madmom-LICENSE`; see §3a. Adds a file to the same non-commercial limit |

### Note on the WDL resampler

Cockos' WDL is distributed under its own zlib-style permissive licence upstream. NAudio
vendors a port of the WDL resampler and ships the whole package under MIT. We consume it
transitively through NAudio's MIT grant and add no separate obligation. Flagged here only
so that a future auditor sees it was considered rather than missed. Risk: **low**.

### Attribution obligations we actually have

MIT and BSD both require that the copyright notice and licence text travel with
binary distributions. Concretely, every release ZIP/installer must contain a
`THIRD-PARTY-NOTICES.txt` carrying, verbatim:

1. NAudio — MIT, Copyright (c) Mark Heath and contributors
2. ONNX Runtime — MIT, Copyright (c) Microsoft Corporation
   *(NVorbis — MIT, Copyright (c) 2020 Andrew Ward; Concentus — BSD 3-clause, Copyright (c) Skype Limited, Xiph.Org Foundation, CSIRO, Microsoft Corporation and others; Concentus.OggFile — MIT)*
3. .NET runtime components — MIT, Copyright (c) .NET Foundation and Contributors
4. S-KEY — code MIT, Copyright (c) 2019-present, Deezer SA; weights for non-commercial research only (§3)
5. ConvNeXt — MIT, Copyright (c) Meta Platforms, Inc. *(the S-KEY architecture derives from it; the licence file ships with the ONNX export)*
6. nnAudio — MIT *(the VQT front-end baked into the ONNX graph derives from it; licence file ships with the export)*
7. madmom's source licence (BSD, 2 clauses), Copyright (c) 2012-2014 Department of Computational Perception, Johannes Kepler University and OFAI *(the beat code in
   `TrayKey.TempoDetection` follows madmom's; §3a)*
8. `mir_eval` — MIT, Copyright (c) 2014 Colin Raffel *(the scoring in `TrayKey.Evaluation`; in the source, not in the app)*

Items 4–6 apply wherever S-KEY's file is, which is a clone's `models/` and no release (§3): the fetch
script writes those three licence files beside it. nnAudio's also covers a part of TrayKey's own networks, and
travels in `traykey-key-LICENSE` (§3b). S-KEY's three are published alongside the model in the Hugging Face
repo, so this is a copy, not a reconstruction.

**Generating `THIRD-PARTY-NOTICES.txt` is a build step, not an afterthought** (done 2026-09-25).
The checked-in `THIRD-PARTY-NOTICES.txt` names every shipped component with its licence text;
`tools/release/build-release.ps1` appends ONNX Runtime's and the .NET runtime's own third-party notices verbatim from
the restored packages, and puts the result beside the exe with `LICENSE.txt`. The model's three licence files and a
provenance note (`PROVENANCE.txt`) go in `models/`. `tools/check-notices.ps1` fails CI (`guards.yml`) when a shipped
project's lock file gains a package the notices do not name.

---

## 3. The S-KEY weights: out of the releases

**The maintainer's decision (2026-12-30): no release after 1.1.0 carries `skey.onnx`,** and the app never listens with it. Without TrayKey's own
networks (§3b) it runs madmom's (§3a). The file stays in the source's fetch script, from Hugging Face, to compare key detectors and for the tests:
that is research, and nothing here hands the weights on. Whoever fetches it does so under Deezer's terms.

**Why.** On 2026-10-27, in commit `80d9590`, Deezer added to the README of `deezer/skey`: "The MIT
license **does not** apply to the model weights in skey.pt. You may use the model weights only for non-commercial research
purposes." The copy we pin is from commit `918b83d` (2025-06-09), which says nothing of the kind, and what the statement
does to a copy taken before it is a question for a lawyer, not for this file. It reaches `skey.onnx`, in the
releases up to 1.1.0, and nothing else: `traykey-key.onnx` holds none of those weights (§3b). The decision below was taken before it, on the condition
that the model is pulled "if Deezer ever says otherwise". The rest of this section is the reasoning as it stood in September 2026.

**What is certain (Confidence: High, read from the sources):**

- `deezer/skey` has a root `LICENSE` containing a verbatim MIT License,
  "Copyright (c) 2019-present, Deezer SA."
- The pretrained checkpoint `skey/models/skey.pt` (0.73 MB) is **committed inside that
  repository**, under that root licence.
- The README states "The code of SKEY is MIT-licensed."
- The Hugging Face ONNX export ships the same Deezer MIT text as its `LICENSE`, plus
  `ConvNeXt-LICENSE` and `nnAudio-LICENSE`.

**Provenance chain (every link pinned; `docs/SETUP.md` section 4 has the full table):**

1. Upstream checkpoint: `deezer/skey`, commit `918b83d273568d5041569bb8068843d19a335726`,
   `skey/models/skey.pt`, SHA-256 `78dfd0ad4fa9434bf7cec70a25934b7c575bda9c80e994700140770ad3a5ead4`.
2. Community ONNX export built from it: `aaatmy/skey-onnx`, commit
   `c04b6a2bc1d82e50b46d8669560d056f3a2344ab`. Its `manifest.json` records link 1's commit and hash.
3. What we ship: six files from link 2, each with a SHA-256 pinned in `models/fetch-models.ps1`,
   which refuses anything that differs.

Link 2 is the only hop we did not make ourselves. We built our own export (`tools/models/`) and found it gives the same key on
every track checked, so link 2 stays: replacing it would change no answer and mean hosting our own weights
([`docs/research/key.md`](research/key.md), "Choosing the first model").

**What is ambiguous (Confidence: Medium):**

- The HF model card says the conversion "does not assign a new license to pretrained
  weights" and that "the original license is preserved in `LICENSE`".
- The HF repo's `license:` metadata field is **empty**.
- Deezer's README says "the **code** … is MIT-licensed" — it does not say "the code and
  the weights", which is the phrasing `beat_this` uses and which would settle it.

**Assessment.** A repository-root MIT licence with weights committed in-tree is a
defensible MIT grant over those weights; the converter's wording reads as caution rather
than as a restriction. Compare `CPJKU/beat_this`, which states explicitly that "the code
and the published model weights are released under the MIT license" — that is what an
unambiguous grant looks like, and Deezer has not written one.

**Mitigations already baked into the plan:**

1. **The weights never enter git.** `models/` is gitignored, and the fetch script pins a hash.
   *(Until 2026-09-23 this item also said releases carried only a pointer, never a copy. The
   maintainer has since decided releases bundle the model; see the decision below.)*
2. **The app works without them.** The `ChromaTemplateKeyDetector` is our own code,
   GPL-3.0-or-later, no downloads. If the S-KEY grant were ever challenged, the app degrades in
   accuracy rather than breaking.
3. **Provenance is documented** — here, in `README.md`, and in the fetch script's output.
4. **Optional action:** ask Deezer Research for an explicit one-line weights-licence
   statement, and/or re-export ONNX from `skey.pt` ourselves (`tools/models/export-skey.py` does) so the
   conversion is first-party and its provenance chain is one hop shorter.

**The maintainer's decision (2026-09-23): the ambiguity is accepted.** The project is non-commercial
open source, and a repository-root MIT licence over weights committed in-tree is the
grant we rely on. `skey.onnx` ships in the release ZIP with `LICENSE`, `ConvNeXt-LICENSE`,
`nnAudio-LICENSE` and a provenance note. It is still never committed to
this repository. If Deezer ever says otherwise, the chroma detector keeps the app working
while the model is pulled.

## 3a. Candidate models, and madmom's key network

S-KEY was the first key model; madmom's key network was added beside it (below). These are the candidates that were weighed
([`docs/research/key.md`](research/key.md)), with what shipping each would mean. Verified 2026-09-23 from
each repository's licence file (GitHub API) and README.

| Model | Code | Weights | Shipping it means |
|---|---|---|---|
| Basic Pitch `nmp.onnx` (Spotify) | Apache-2.0 | Apache-2.0 (in the package) | Include the Apache-2.0 text and Spotify's notice |
| KeyNet `keynet.pt` (`a1ex90/MusicalKeyCNN`) | MIT | In-tree under the repo's MIT | MIT notice; same "in-tree, not named" situation as S-KEY |
| OpenKeyScan 3 (`rekordcloud/openkeyscan-analyzer`) | MIT | In-tree under the repo's MIT | As KeyNet |
| madmom `key/2018/key_cnn.pkl` (CPJKU) | BSD | **CC BY-NC-SA 4.0** | The converted ONNX file is an adaptation, so it is CC BY-NC-SA too. Credit CPJKU and link the licence; those files may not be used commercially (§1). Accepted: it ships (below). |
| KeyMyna heads / Myna encoder | none stated | none stated (Google Drive) | Not shippable as-is: there is no licence to follow. Watch list only. |

**madmom's key network (checked 2026-09-28).**

- **The file:** `tools/models/export-madmom-key.py` converts `key/2018/key_cnn.pkl` (madmom_models `7e3dc1b`) into
  `madmom-key.onnx`. The conversion is an adaptation, so it is CC BY-NC-SA 4.0 as the weights are.
- **How it reaches people:** it is hosted as an asset of this repository's prerelease `models-madmom-key-2018`,
  with `madmom-LICENSE` and the export's manifest, never in git. `models/fetch-models.ps1` fetches it, pinned by
  SHA-256.
- **What a release carries:** a release that includes it carries `madmom-LICENSE`, an attribution in
  `THIRD-PARTY-NOTICES.txt` and a provenance section in `models/PROVENANCE.txt`. Those files may not be used
  commercially, which the maintainer accepted in principle (above); the rest of the release has no such limit.
- **The code:** unchanged, GPL-3.0-or-later; madmom's own code (BSD) is not used, only its weights, in our graph.
- **Without it:** nothing changes while TrayKey's own networks are there (§3b); without those too, the app has only its basic key detector.
  `fetch-models.ps1 -SkipMadmom` leaves it out.

**madmom's chord network, for comparing.** It named the chords of the song window until TrayKey's own (§3c) took its place, and releases up to 1.1.0 carry it.

- **The files:** `tools/models/export-madmom-chords.py` converts `chords/2016/chords_cnnfeat.pkl` and `chords_cnncrf.pkl` (madmom_models `7e3dc1b`, the same commit as the key's, pinned by
  SHA-256 in the script) into `madmom-chords-frontend.onnx`, `madmom-chords.onnx` and `madmom-chords-crf.json`. The conversion is an adaptation, so it is CC BY-NC-SA 4.0 as the weights are.
- **How it reaches people:** it does not. It is hosted as assets of this repository's prerelease `models-madmom-chords-2016`, with `madmom-LICENSE` and the export's manifest, never in git
  (`tools/models/README.md` says how the release is re-created, and `tools/models/madmom-chords-release-notes.md` holds its notes). `models/fetch-models.ps1` fetches it, pinned by SHA-256, for the
  tests and for `--chord-model madmom`; the app never reads chords with it and `tools/release/build-release.ps1` leaves it out.
- **The code:** unchanged, GPL-3.0-or-later; madmom's own code (BSD) is not used, only its weights, in our graphs.

**madmom's online beat networks (checked 2026-10-04).**

- **The files:** `tools/models/export-madmom-beats.py` lays the eight networks of `beats/2016/beats_lstm_1.pkl` to `beats_lstm_8.pkl` (madmom_models `7e3dc1b`, pinned by SHA-256 in the script) out in one file,
  `madmom-beats.json`, with the filterbank of madmom's front end cut at 22,050 Hz. The re-layout is an adaptation, so it is CC BY-NC-SA 4.0 as the weights are. The C# that runs them (the front end, the
  LSTMs, the DBN tracker: `BeatFrontEnd`, `LstmNetwork`, `BeatDbn`, `MadmomBeatFollower`) is written again in C# and held to madmom's output by tests, but it follows madmom's algorithms
  closely enough that it should be treated as derived from madmom's source code, which is BSD (2 clauses, Copyright (c) 2012-2014 Department of Computational Perception, JKU Linz,
  and OFAI). So madmom's copyright notice and conditions travel in `THIRD-PARTY-NOTICES.txt`, and the code is GPL-3.0-or-later as a whole: the BSD licence is compatible with the GPL, and its notice is kept (each of those files starts with it).
  (The key network above is different: only its weights are used, in our graph.)
- **How it reaches people:** hosted as assets of this repository's prerelease `models-madmom-beats-2016`, with `madmom-LICENSE` and the export's manifest, never in git (`tools/models/README.md` says how the release is re-created, and
  `tools/models/madmom-beats-release-notes.md` holds its notes). `models/fetch-models.ps1` fetches it, pinned by SHA-256; if the release cannot be fetched the script warns and the light has no beat.
- **What a release carries:** `madmom-LICENSE`, `THIRD-PARTY-NOTICES.txt`'s attribution and a provenance section in `models/PROVENANCE.txt` (`tools/release/build-release.ps1`); those files share the non-commercial limit (§1).
- **Without it:** the key's light follows the energy and the peaks, with no beat, and `fetch-models.ps1 -SkipBeats` leaves it out.

## 3b. TrayKey's own key networks

`traykey-key.onnx` is made by this project (`tools/models/train-key`), and is what the app listens with. Added 2026-12-29.

- **What is in it:** two networks of our own, each from random weights, a spectrogram of our own, nnAudio's VQT (MIT), and the fusion of the two answers.
  The VQT's settings are the ones S-KEY chose, and its filters are what nnAudio computes from them: compared with those in Deezer's checkpoint, equal to the bit.
- **Its licence:** GPL-3.0-or-later, as the code is, with nnAudio's MIT notice in `traykey-key-LICENSE` (`tools/models/train-key/LICENSE-MODEL.txt`). It has
  no non-commercial limit.
- **What it does not hold:** anything of Deezer's weights. A third network, S-KEY's shape from its MIT source and started from random weights, helped to label
  the clips below and does not ship.
- **What it learned from:** the key labels of FMAKv2 and FMAK (CC BY 4.0) and of Beatport EDM Key (CC BY-SA 4.0), their audio, and the clips of FMA large
  (Defferrard, Benzi, Vandergheynst and Bresson, ISMIR 2017; [mdeff/fma](https://github.com/mdeff/fma)), each under the Creative Commons licence its artist
  chose, some of them NonCommercial or NoDerivatives. The audio was read on one machine and none of it is in the file or the repository. That trained weights
  are not a copy or an adaptation of the recordings or the labels they learned from is this project's reading (§6), not a settled point of law.
- **What it did not learn from:** another model's answers. The clips were labelled by networks trained here on the songs' labels alone (`teacher.py`), so nothing
  of S-KEY's or madmom's weights is distilled in it.
- **How it reaches people:** as an asset of the prerelease `models-traykey-key-1`, with its licence, never in git; `fetch-models.ps1` pins both by SHA-256.

## 3c. TrayKey's own chord network

`traykey-chords.onnx` and `traykey-chords-crf.json` are made by this project (`tools/models/train-chords`), and name the chords in the song window. Added 2027-01-02.

- **What is in it:** one network of our own, from random weights, behind a spectrogram of our own. The CRF file holds the class names and one number, what
  a change of chord costs. No part of madmom's or of anyone else's weights is in either.
- **Its licence:** GPL-3.0-or-later, as the code is (`tools/models/train-chords/LICENSE-MODEL.txt`, shipped as `traykey-chords-LICENSE`). It has no
  non-commercial limit.
- **What it learned from**, all of it offered under licences that allow commercial use:

| Collection | Licence | What it taught |
|---|---|---|
| AAM: Artificial Audio Multitracks (Ostermann, Vatolkin and Ebeling, EURASIP JASMP 2023; [Zenodo 5794629](https://zenodo.org/records/5794629)), 700 pieces | CC BY 4.0 | chords, keys, notes |
| RUBATO (Venohr, Schafferhans, Ding, Schwär and Weiß, 2026; [Zenodo 23472735](https://zenodo.org/records/23472735)), the 309 recordings that have a chord annotation and are CC0, public domain, CC BY or CC BY-SA themselves | CC BY 3.0 | chords, keys, notes |
| MusicNet (Thickstun, Harchaoui and Kakade, ICLR 2017; [Zenodo 5120004](https://zenodo.org/records/5120004)), 237 recordings | CC BY 4.0 | notes, and chords worked out from them |
| Slakh2100 (Manilow, Wichern, Seetharaman and Le Roux, WASPAA 2019; [Zenodo 4599666](https://zenodo.org/records/4599666)), 1,633 mixes, without the works of its set that the scored sets hold | CC BY 4.0 | notes, and chords worked out from them |
| Guitar-TECHS (Pedroza, Abreu, Corey and Roman, ICASSP 2025; [Zenodo 14963133](https://zenodo.org/records/14963133)) | CC BY 4.0 | chords, notes |
| FMAKv2 (Kong) and FMAK (Wong and Hernandez), 4,249 songs; Beatport EDM Key (Faraldo), 1,344 clips | CC BY 4.0; CC BY-SA 4.0 | keys; the songs of FMAKv2 also chords, as an earlier network of ours names them |
| Tracks composed by program for this project, 3,000 of a minute and 2,993 of 30 s to 3 minutes whose every chord was set beforehand | ours; played by free soundfonts, by synthesizers of our own and by the factory sounds of Surge XT (GPL-3.0), none of which is in the files | chords, keys, notes |

- **The FMA recordings** behind FMAKv2's labels are each under the Creative Commons licence its artist chose, some of them NonCommercial or
  NoDerivatives, as for the key networks (§3b). The audio was read on one machine and none of it is in the files or the repository. That trained weights are not a
  copy or an adaptation of what they learned from is this project's reading (§6), not a settled point of law.
- **What it did not learn from:** another model's answers, but those of networks trained here on the same collections. Nothing of madmom's or S-KEY's is
  distilled in it.
- **How it reaches people:** as assets of the prerelease `models-traykey-chords-1`, with its licence, never in git; `fetch-models.ps1` pins each by SHA-256.

---

## 4. Rejected dependencies, and the copyleft ones under the GPL

Recorded so nobody re-proposes them without knowing the cost. Since 2026-11-26 the project is GPL-3.0-or-later (§1), so the licence of the GPL ones no longer blocks them; they were also worse or costlier, so they stay rejected, and adopting one is a decision for the maintainer like any component swap. A GPLv2-only library would still be incompatible.

| Library | Licence | Under the GPL-3.0-or-later project |
|---|---|---|
| **libKeyFinder** | GPL-3.0 | Compatible with GPLv3 now. Still rejected: classical key detection is far behind S-KEY and the wrapper is native interop. |
| **aubio** | GPL-3.0 | Compatible with GPLv3 now. Still rejected: our own tempo estimator avoids native interop. |
| **Essentia** | AGPL-3.0 | A GPLv3 work may be combined with AGPLv3 code (§13 of each licence), but the whole would then carry AGPL's network clause. Rejected. |
| **SoundTouch** | LGPL-2.1 | LGPL-2.1 can be used with GPLv3 code (relicensable to GPL). Real obligations for a small win: rejected. |
| **madmom models** | BSD code / **CC BY-NC-SA 4.0 models** | Non-commercial for those files. "NonCommercial" is not an OSI-approved licence and no licence is listed as compatible with BY-NC-SA 4.0, so the files ship as separate works beside the GPL code (§1). *First rejected for its licence, later adopted as the second key model (§3a).* We use madmom's weights, and the beat code follows its source (§3a). |
| **NWaves** | MIT | Licence is fine; rejected on maintenance grounds (last pushed 2022-09-27) and because NAudio.Core already covers FFT and resampling. |

**A note on copyleft.** They were rejected on their merits, not because they are copyleft: a permissive option was also the better technical one (S-KEY is ~19 MIREX points ahead of classical key detection, and our own tempo estimator avoids native interop).

---

## 5. Development-only dependencies (not shipped to users)

These do not affect the distribution licence of the app. Versions are the ones `dotnet list
package --include-transitive` reports today; each licence was read from the package's own
`.nuspec` in the local NuGet cache (2026-09-21). The full install list is in
[`SETUP.md`](SETUP.md).

| Tool | Version | Licence | Purpose |
|---|---|---|---|
| xUnit.net v3 (`xunit.v3` plus `.assert`, `.common`, `.core.mtp-v2`, `.extensibility.core`, `.mtp-v2`, `.runner.common`, `.runner.inproc.console`) | 4.0.3 | Apache-2.0 | Test framework; hosts Microsoft.Testing.Platform itself |
| `xunit.analyzers` | 2.3.0 | Apache-2.0 | Compile-time test analyzers |
| Microsoft.Testing.Platform (`.MSBuild`, `.Extensions.TrxReport.Abstractions`) | 2.5.2 | MIT | The test runner `dotnet test` uses on .NET 10 |
| `Microsoft.Testing.Extensions.Telemetry` | 2.5.2 | MIT | Pulled in by xunit.v3; **see the telemetry note below** |
| `Microsoft.ApplicationInsights` | 2.23.0 | MIT | Pulled in by the telemetry extension |
| `Microsoft.Bcl.AsyncInterfaces`, `Microsoft.Win32.Registry`, `System.Security.AccessControl` | 6.0.0, 5.0.0, 6.0.1 | MIT | Transitive, test project only |
| .NET SDK 10 | 10.0.404 | MIT | Build |
| Inno Setup | 7.1.1 | Its own permissive licence (any use, commercial included; the installers it makes may be distributed freely; jrsoftware asks commercial users to buy a licence, "not strictly required"). A general-purpose tool used unmodified, so not part of the Corresponding Source | Builds the per-user installer (`installer/TrayKey.iss`). Its setup stub, and the language files the installer uses (`Default.isl`, `Spanish.isl`, its own translations), ship inside the installer, not in the app |

(Earlier revisions of this table listed xUnit v2, `xunit.runner.visualstudio` and
`Microsoft.NET.Test.Sdk`. The project moved to xunit.v3 on Microsoft.Testing.Platform, which needs
none of them - see `tests/TrayKey.Tests/CLAUDE.md`.)

Apache-2.0 on test-only packages carries no obligation for our shipped binaries, since
none of them is distributed with the app.

**Telemetry note (test runs only).** `xunit.v3` brings in `Microsoft.Testing.Extensions.Telemetry`,
which lets the test host report usage data to Microsoft. It exists only in the test project and
never reaches the app or a release artefact, so the brief's "no telemetry" rule is not breached
for what we ship - but it is worth honouring in the dev loop too: run tests with
`TESTINGPLATFORM_TELEMETRY_OPTOUT=1` (and `DOTNET_CLI_TELEMETRY_OPTOUT=1` for the SDK's own CLI
telemetry). Both names are present in Microsoft.Testing.Platform 2.4.0's assembly; whether an
un-opted-out run actually sends anything has not been observed.

**Python tools for the S-KEY export, development only.** `tools/models/export-skey.py` and
`verify-skey-export.py` run under a throwaway virtual environment (`tools/models/requirements.txt`,
pinned) and produce the two `models/skey-*.onnx` files. Nothing here is imported by the app or
shipped; only the *output* graphs are, and they are S-KEY's weights, so section 3 governs them.
Licences read from each package's installed metadata (2026-09-24):

| Package | Version | Licence |
|---|---|---|
| PyTorch (`torch`), `torchaudio` | 2.13.0, 2.11.1 | BSD-3-Clause |
| NumPy, SciPy | 2.2.6, 1.18.1 | BSD |
| `soundfile` | 0.13.1 | BSD-3-Clause (its wheel bundles libsndfile, LGPL-2.1, used dynamically) |
| `einops`, `nnAudio` | 0.8.1, 0.3.3 | MIT (nnAudio's VQT is the front end inside S-KEY; its licence file is in `models/`) |
| `onnx` | 1.23.0 | Apache-2.0 |
| `onnxruntime`, `onnxscript` | 1.30.0, 0.7.2 | MIT |
| `tqdm` | 4.70.1 | MPL-2.0 and MIT |
| `uv` (installs and runs the above) | 0.12.18 | MIT or Apache-2.0, per its repository (not read locally) |
| `deezer/skey` source, read and run to export | `918b83d` | MIT (weights: section 3) |

**Python pilots (`tools/research/pilots/`), development only.** Research scripts that screened ideas for the key detector
([`docs/research/key.md`](research/key.md)); nothing is imported by the app or shipped. Their two pinned environments are in that folder
(2026-09-28). What they add to the list above:

| Package or model | Version | Licence | Used for |
|---|---|---|---|
| `librosa`, `soxr`, `numba`, `audioread` | 0.11.0, 1.1.0, 0.67.0, 3.1.0 | ISC; LGPL-2.1 (soxr's library, used dynamically); BSD-2; MIT | decoding, resampling, CQT, HPSS, tuning |
| `scikit-learn`, `pandas`, `openpyxl` | 1.9.1, 3.0.6, 3.1.5 | BSD-3; BSD-3; MIT | fitting the second-stage pilots; reading the datasets' spreadsheets |
| PyTorch (CPU) | 2.14.0 | BSD-3 | running KeyNet |
| madmom, built from git | `27f032e` (0.17.dev0) | BSD code; **CC BY-NC-SA 4.0 models** | its 2018 key CNN, run locally (§3a) |
| KeyNet (`a1ex90/MusicalKeyCNN`) | `61d8fc1` | MIT (code and weights) | run locally (§3a) |


**`mir_eval` (`tools/research/beats/`), development only.** The reference the C# beat scorer is held to: `mireval_fixtures.py` runs it once to write `tests/TrayKey.Tests/Fixtures/beat-scoring.json` (beat times, no audio) and
nothing imports it at run time or ships it.

| Package | Version | Licence | Used for |
|---|---|---|---|
| `mir_eval` | 0.8.2 | MIT | beat-tracking scores and chord comparison and segmentation scores, the numbers the fixtures (`beat-scoring.json`, `chord-scoring.json`) hold |
| `numpy` | 2.4.6 | BSD-3-Clause and others, per its metadata | mir_eval's own arrays |

TrayKey's own C# does the same scoring (`TrayKey.Evaluation`, which only the command line and the tests use; `KeyComparison` in Core for the
weighted key score). It writes `mir_eval`'s definitions again and is held to its output on those fixtures, so `mir_eval`'s MIT notice is in
`THIRD-PARTY-NOTICES.txt` all the same.

The project's website is a separate repository, and the licences of its dependencies are listed there (`LICENSES.md`); nothing of it is in the app or any release artefact.

---

## 6. Data and models used only for evaluation

If we evaluate against GiantSteps, GTZAN, FMAKv2 or similar datasets, **those datasets
carry their own licences and are frequently research-only**. They must never be committed
to this repository, and any evaluation harness must read them from a user-supplied local
path. Our committed test fixtures are **synthesised** (generated chord progressions and
click tracks at known keys and tempos), which makes them licence-free, deterministic, and
checkable in CI.

GTZAN (decided 2026-09-23) comes from three places, fetched by
`tools/datasets/fetch-gtzan.ps1`. Verified 2026-09-23:

| Part | Source | Terms |
|---|---|---|
| Audio, 1,000 excerpts of commercial recordings | Hugging Face `marsyas/gtzan` (the Marsyas host no longer answers) | No licence stated on the dataset card. The recordings are copyrighted, so: local evaluation only, never committed, never redistributed |
| Key labels | `audiocontentanalysis/dataset-gtzan-key` (Alexander Lerch) | MIT |
| Tempo labels | GTZAN-Rhythm v2 (Marchand, Fresnel, Peeters, IRCAM, 2015) | The paper is CC BY 4.0. The data carries no licence, and its README asks that users cite Marchand and Peeters, "Swing Ratio Estimation", DAFx-15, 2015 |

What is committed from an evaluation run is `docs/eval/*.json`: per-track file names, the labels
those datasets supply (key and BPM), and our own results. No audio. The GTZAN baselines carry
IRCAM's BPM labels (no licence stated); if that is ever a problem, strip `TrueBpm` from `docs/eval/gtzan.json` and `chroma-gtzan.json`.

For the beat light (checked 2026-10-03), the beat annotations for GTZAN and Ballroom come from the Beat This! repository (`CPJKU/beat_this_annotations`, tag v1.1, commit `890407d`; MIT; Foscarin, Schlüter and Widmer, ISMIR 2024), which took them from Sebastian Böck's ISMIR 2019 collection and asks that its sources be cited. `tools/datasets/fetch-beat-annotations.ps1` fetches the archive (pinned by SHA-256) to a folder outside the repository; only the beat scores of our own runs are ever committed, never the annotations or the audio.

For the microphone's room floor, recordings of real rooms come from DEMAND (Thiemann, Ito and Vincent, "The Diverse Environments Multi-channel Acoustic Noise Database", ICA 2013, [zenodo.org/records/1227121](https://zenodo.org/records/1227121); checked 2026-10-14). The record gives two licences, CC BY 4.0 in its rights and CC BY-SA 3.0 in its description; it is used for development only: `tools/datasets/fetch-demand.ps1` fetches seven environments (each archive checked against the MD5 the record lists) to a folder outside the repository, and nothing of it is committed or shipped, only the scores of our own runs.

For the key fusion (checked 2026-09-28 on each Zenodo record):

| Dataset | What it is | Terms |
|---|---|---|
| GiantSteps+ (Faraldo, Camhi; Zenodo 4153506) | an expert re-annotation of 600 GiantSteps Key tracks: key, confidence, pitch-class set, modes, key changes | CC BY-SA 4.0. Only the labels are needed; the audio is GiantSteps' own |
| Beatport EDM Key (Faraldo; Zenodo 1101082) | 1,486 two-minute EDM previews with expert keys and confidence (GiantSteps-MTG) | CC BY-SA 4.0 for the annotations; the audio archive is Beatport previews distributed for research: local only |
| FMAKv2 (Kong; Zenodo 12759100) and FMAK (Wong, Hernandez; Zenodo 10719860) | 5,489 full songs from the Free Music Archive with expert keys | labels CC BY 4.0; the audio is each artist's Creative Commons licence, kept local all the same |

Weights fitted on these (the fusion weights, a fine-tuned network) are ours; the datasets are credited in the
fitting script and in [`docs/research/measuring.md`](research/measuring.md).

For the chords of the song analysis window (`traykey --eval --chords`; checked 2026-10-03 on each Zenodo record):

| Dataset | What it is | Terms |
|---|---|---|
| GuitarSet (Xi, Bittner, Pauwels, Ye, Bello; Zenodo 3371780, v1.1.0) | 360 excerpts of acoustic guitar with the chords as the lead sheet gave them and as played; the 180 comping excerpts are scored | CC BY 4.0, annotations and audio. Used only to evaluate: `tools/datasets/fetch-guitarset.ps1` writes `.lab` files outside the repository |
| AAM (Ostermann, Vatolkin, Ebeling; Zenodo 5794629, v1.1.0) | 3,000 algorithmic pieces rendered from real instrument samples, with exact chords, keys and beats; a seeded sample of 300 of the first 1,000 is scored, and the chord network learned from the other 700 (§3c) | CC BY 4.0. The audio stays outside the repository |
| Beethoven Piano Sonata Dataset (Zeitler, Weiß, Konz, Müller; Zenodo 12783403, v2) | The first movements of the 32 piano sonatas in four public-domain recordings, with global and local keys and chords; all 128 recordings are scored for key and chords | CC BY 3.0. Used only to evaluate: `tools/datasets/fetch-bpsd.ps1`; the audio stays outside the repository |
| Schubert Winterreise Dataset (Weiß et al.; Zenodo 10839767, v2.1) | 24 songs in two recordings, with global and local keys and chords; all 48 are scored for key and chords | CC BY 3.0; the SC06 performance may not be redistributed in modified form. `tools/datasets/fetch-winterreise.ps1`; the audio stays outside the repository |
| RWC Music Database: Popular Music (Goto et al., ISMIR 2002; audio Zenodo 17177919, chords [`rwc-music/rwc-annotations`](https://github.com/rwc-music/rwc-annotations)) | 100 pop songs recorded for research, with chords; all are scored | CC BY-NC 4.0. Used only to evaluate, never to teach or to choose: nothing of it is in the repository or a release |

What is committed of our runs is `docs/eval/*.json`: per-track file names, the labels the datasets supply (key and BPM) and our own results, never audio. [`docs/eval/README.md`](eval/README.md)
says which dataset each file scores and under what terms its labels are used. GiantSteps Key and Tempo, Ballroom and GTZAN's tempo labels carry no licence: they appear as numbers beside our
results, with the credit the datasets ask for, and nothing else of them is committed.

---

## 7. Maintenance checklist for this file

Update this document whenever:

- a dependency is added, removed, or has its version bumped;
- an upstream project changes its licence (re-check on every major version bump);
- Deezer changes its terms for the S-KEY weights (§3);
- a release is cut — confirm `THIRD-PARTY-NOTICES.txt` in the artefact matches §2.
- a new source file is added: it starts with the SPDX header (`.editorconfig` has the C# one; `tools/check-style.ps1` checks the scripts).
