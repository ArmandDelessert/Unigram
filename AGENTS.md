# Working in Unigram

For anyone, person or agent, changing this repository. Unigram is the official Telegram app for
Windows: C# on XAML, C++/WinRT for drawing, media and calls, Rust for a few libraries, and TDLib
for everything that talks to Telegram. The repository is public and GPL-3.0: whatever is committed,
a commit message included, stays readable in its history.

Read this whole file before your first change. The rules marked **hard rule** have no exceptions
unless the maintainer, Fela, gives one for a specific case.

## Where the app is going

- **`Telegram.WinUI.csproj` is what ships.** WinUI 3 on the Windows App SDK, .NET 10 with
  NativeAOT in Release, solution `Telegram.WinUI.slnx`. From December 2026 the Store release is
  WinUI for every user, x64 and ARM64. Design for it, measure on it, optimise for it, and reason
  about production from it: crashes, timings and whether a code path is live.
- **It stays on .NET 10. Don't move it to 11.** From .NET 11 the runtime needs an x86-64-v2 CPU
  (SSE4.2, POPCNT) and fails fast in `RhInitialize` before any managed code runs. Windows 10 PCs
  without one still run the app. Every other .NET project is on 10 too: the app references the
  build tools (the Rewriter, `Telegram.Generators.Cli`), and a project can't reference one that
  targets a newer framework.
- **`Telegram.csproj` (UWP, .NET Native) is the rollback.** Nothing ships from it while WinUI
  holds, but it is kept until WinUI is known not to need one: it has to compile and behave, and
  its language and compiler constraints below still bind every shared file. It gets the fallback,
  never the design: see *Writing for both flavours*.
- **`Telegram.Modern.csproj` is dead.** It is not maintained and does not build. Never build it,
  fix it, reason about production from it, or add a file to it. The same goes for
  `Telegram.Modern.slnx`, `Build.Modern.ps1` and `Telegram.Msix.Modern/`.

## Map of the repository

`notes/architecture.md`, where it exists, maps the app subsystem by subsystem: what each part owns,
its key types, how the rest of the app reaches it, and its traps. Read the section for the area you
are about to touch before exploring it. It is faster than grepping your way in, and it names
constraints a grep will not show you. It is hand-verified, not generated: each section records the
commit it was checked against, and the `SessionStart` hook `.claude/hooks/map-staleness.ps1` names
the sections whose files have moved since. Treat a stale section as a lead, not a fact, and read
the source. When a change alters what a section describes, update that section and its `verified=`
SHA together with the change. Like every note, the map is never committed (see *Markdown*).

| Path | What it is |
| --- | --- |
| `Telegram/` | The app. One source tree, built by `Telegram.WinUI.csproj` and `Telegram.csproj`. |
| `Telegram.Td/` | The TDLib API types (`Telegram.Td.Api`), generated from `td_api.tl`, with their JSON parsers and `Vector<T>`. A project of its own so other generators see the types. |
| `Telegram.Generators/` | Roslyn generators: the TDLib schema, `Strings` from `Resources.xml` and the session resolver (`[GenerateResolver]`). `Telegram.Generators.Cli/` runs the schema one by hand. |
| `Telegram.Generators.WinRT/` | Analyzers TG1001/TG1002 (a managed collection boxed into WinRT with no exposure entry) and a cast-root generator. |
| `Telegram.Native/` | C++/WinRT: Direct2D/DirectWrite surfaces and text layout, ffmpeg media and audio, OCR, speech, language identification, D3D scenes, platform glue (`NativeUtils`). |
| `Telegram.Native.Calls/` | tgcalls and WebRTC: 1:1 calls (`VoipManager`), group calls (`VoipGroupManager`), livestreams (`Broadcast/`). |
| `Telegram.Native.Widgets/` | The widget view and renderer over the Rust widgets engine. |
| `Telegram.Rust/` | Cargo-driven project: `telegram-rust`, the one staticlib holding every Rust dependency of `Telegram.Native`, plus the widgets engine. |
| `Telegram.WinUI.Projection/`, `Telegram.Native.Projection/` | CsWinRT 3 projections for the WinUI flavour. The `.props` holds the `TelegramCsWinRT` switch. |
| `Telegram.WinUI.Rewriter/` | WinUI build tool: writes `GlobalUsings.WinUI.cs` and patches the markup XAML cannot remap. Each rule has an expected match count, and the build fails on a mismatch. |
| `Telegram.Stub/` | Full-trust helper of the packaged UWP app (tray icon, passkeys). Targets .NET 10 on purpose: leave it out of TFM sweeps. |
| `Telegram.Updater/`, `Telegram.Installer/` | Updater and Inno Setup script of the unpackaged WinUI build. |
| `Telegram.Msix/` | The one hand-kept release manifest, whose version the WinUI release takes, and the UWP package (`Telegram.Msix.wapproj`), kept for a rollback. |
| `Telegram.Benchmarks*/` | TDLib JSON parsing benchmarks. In no solution. |
| `Libraries/` | Submodules (`.gitmodules`: tdlib, tgcalls, libprisma, tlottie and others), vendored sources, `tdjson/` (TDLib's build script, patch and `td_api.tl`), the vcpkg overlay ports, rebuilt Win2D projections. Built outputs (`winui/`, tdjson triplets) are untracked. |
| `Tools/` | `IconFont` (SVG to `Telegram.ttf`), `ThemeDefaults`, `Screenshots` (Store screenshots through `MockClient`), `WinRTExposure`. `AndroidStrings`, which reads the language pack, is not tracked and exists only in a maintainer's checkout. |
| `Documentation/` | Public docs: build instructions, shortcuts, TDLib logs. |
| `.claude/` | Hooks (`git-guard.ps1`, `git-unlock.ps1`, `map-staleness.ps1`) and the `changelog` and `crash-triage` skills. |

Inside `Telegram/`:

| Folder | What it is |
| --- | --- |
| `Td/` | The TDLib client (`Client`, P/Invoke into tdjson) and about 50 app-made `Td.Api` types. |
| `Services/` | Per-account services: `ClientService`, `Session` and `Session.Registrations.cs`, `LifetimeService`, `EventAggregator`, `Settings/`, `Theme/`, `Updates/`, `ViewService/`, `Calls/`. |
| `Navigation/` | `NavigationFrame`, `NavigationService`, `NavigationPage`, `ViewModelBase`, `BootStrapper`, `WindowContext`. |
| `ViewModels/` | View models, and `Delegates/`, the interfaces a view model pushes updates through. |
| `Views/` | Pages (`HostedPage`, `CorePage`), `Popups/`, `Settings/`. |
| `Controls/` | Custom controls: `Cells/`, `Chats/` (history, composer), `Messages/` (bubbles, `Content/`, `Service/`), `Stories/`, `Gallery/`, `Drawers/`, `RichEditor/`, `ModalPopup`, `FormattedTextBlock`, `AnimatedImage`. |
| `Collections/` | `DiffObservableCollection`, incremental and search collections. |
| `Common/` | Helpers: `Theme`, `Locale`, `UpdateManager`, `ApiInfo`, `AppPaths`, `AppIdentity`, `CanvasFonts`, `WatchDog`, `Profiler`, `ThumbnailController`. |
| `Storage/`, `Compat/`, `Shims/` | Storage shims (`FileItem`, `FolderItem`, `FileItemIO`, `StorageEdge`), WinUI stand-ins for UWP APIs, and platform gap patches. |
| `Streams/`, `Composition/`, `Charts/`, `AI/` | Animated media sources, raw composition visuals, statistics charts, OCR text selection. |
| `Strings/` | `en/Resources.xml`, the only string source, and per-language `.resw` stubs. |
| `Themes/`, `Assets/` | XAML resource dictionaries; fonts (the `Telegram.ttf` icon font), LottieGen icons, models. |

## Hard rules for this public repository

### Markdown is never committed

**Hard rule:** no `.md` file is added to this repository or changed in a commit: not `notes/`, not a
review or todo doc, not a new README. Notes are written and kept in the working tree; one worth
keeping in git goes to a separate private repository, never here.

The exceptions are the public docs already tracked: `README.md`, `CHANGELOG.md`, `CONTRIBUTING.md`,
`CODE_OF_CONDUCT.md`, `Documentation/`, the tool READMEs and `.claude/skills/`. They may be edited;
nothing new joins them. Deleting a tracked `.md` is always allowed.

`.gitignore` ignores `*.md` and `notes/`, and `.claude/hooks/git-guard.ps1` refuses any `git add` or
`git commit` that would add or change one, including from a scratch `GIT_INDEX_FILE`. A refusal
means the file stays out: never `git add -f` it or route around the hook.

### Other Telegram clients are never named

**Hard rule:** nothing that lands in this repository names another Telegram client, by product or
platform name, nor their insides: class and method names, source or asset paths, language-pack key
prefixes of another app, box or style names. This covers code comments, XML docs, XAML and XML
comments (`Resources.xml` included), string names, commit messages and PR descriptions.

Unigram is an official Telegram app. It behaves like the other Telegram apps because that is what it
is, and nothing in it needs to justify a choice by pointing at another one. Porting from another
client is fine; saying so is not. Write the comment about the behaviour itself: the number, the
order, the rule and why it holds. If all a comment says is "as X does", delete it.

The exceptions are functional, never prose: identifiers the API or the platform defines (device and
platform types such as `SessionDeviceTypeAndroid`, localization target names, package identities,
submodule and library paths such as tgcalls' `platform/tdesktop`), user-facing text from the
language pack, and `Tools/AndroidStrings`, which exists to read that pack. Notes, which are never
committed, may say where something came from.

### No secrets

`Telegram/Constants.Secret.cs` holds the API id and hash and is never committed. Never commit keys,
tokens, logs or crash dumps, and never put crash counts, user impact numbers or user data in a
commit, a comment or a PR.

## Git

The main checkout is shared: the maintainer edits it while agents work in it, and they all share one
index and one HEAD. `git-guard.ps1` enforces part of this, and refuses:

- a sweeping `git add` (`-A`, `-u`, `.`, `:/`, `*`): name every path;
- `git commit -a`, and a bare `git commit` without `-- <paths>`: name the paths;
- committing a path with both staged and unstaged changes;
- `git reset --hard` and `git clean -f`, which would destroy someone else's work;
- staging or committing while another session holds the worktree's git lock (15 minutes; the Stop
  hook releases it).

Beyond the hook:

- **Work in the main checkout, on the current branch,** unless asked otherwise. Don't cut a branch,
  switch branches or start a worktree unasked.
- **Commit only your own changes.** The tree is usually dirty with someone else's work: run
  `git status --short -- <path>` before your first edit of a file, leave what isn't yours as it is
  (a file not yours is not one to clean up), and stage only your lines. `git commit -- <paths>`
  commits the working-tree content, so `git add -p` staging does not survive it. Where a file mixes
  your lines with someone else's, commit through a scratch index:
  1. `GIT_INDEX_FILE=<scratch> git read-tree HEAD`
  2. `GIT_INDEX_FILE=<scratch> git apply --cached <your hunks>` (with context, never `--unidiff-zero`)
  3. check `GIT_INDEX_FILE=<scratch> git diff --cached --stat HEAD`
  4. `GIT_INDEX_FILE=<scratch> git commit -m "..."`, in a call of its own.

  Put the prefix on every call rather than exporting it: a commit against a missing scratch index
  commits an empty tree. Don't leave anything staged in the shared index between steps, where
  another session's commit can pick it up.
- **Edit files in place.** Change the lines that change; don't rewrite a whole file, which drops
  usings and clobbers edits made meanwhile. If a rewrite can't be avoided, diff it against
  `git show HEAD:<path>` and account for every line removed. Files open in Visual Studio can be
  saved back over your edits: a sharing violation means the file is open, so stop rather than retry.
- Before creating a file, check the name is free; after, it must show `??` in `git status`, not `M`.
- Never grep or glob recursively over the whole checkout: worktrees, `obj/` and `bin/` are many
  GB. Use `git grep` or a scoped search, and remember that `git grep` skips untracked files (new
  files, `td_api.tl`), so a sweep must cover them too.
- A string key, a `Telegram.csproj` entry or anything else a commit's code needs goes in the same
  commit. Strip temporary timing, counters and probes before committing.
- **Commit messages are one line**: what changed, and nothing else. No body and no trailers,
  `Co-Authored-By` included. Look at `git log` for the tone ("Fix crash when the landing page is
  opened again"). A change that needs more than a line should be split; anything worth recording
  at length goes in the PR description.
- **Every commit compiles.** A rebase checks only its tip, so a series rewritten by a rebase needs
  each commit it changed checked, unless it replays already-checked commits unchanged.
- **No merge commits.** Replay branches linearly. Never force-push a shared branch.
- When a branch is wanted, branch from `origin/develop`, never from a local `develop`, which often
  carries unpushed private work; read `git log --oneline origin/develop..HEAD` before every push.
  `git worktree add -b <name> <dir> origin/develop` sets the upstream to `develop`: unset it at once.
  PRs target `develop` and are rebase-merged; a PR stacked on another merges into its base.
- Rewrite history without touching the shared tree: rebuild in a `--no-checkout` scratch worktree,
  move the ref with `git update-ref <branch> <new> <old>`, and prove it with `git diff <old> <new>`.
- Commit and push only when asked. GitHub keeps a PR's commits readable after a squash, so nothing
  that must stay private may be in any pushed commit.
- Submodules build from their working trees: uncommitted hunks in `Libraries/tdlib` or
  `Libraries/tgcalls` ship, and a `git checkout` or `git clean` inside one silently changes the
  product. `git stash` does not touch submodule content.

## Building

`Documentation/Build-instructions.md` is the setup: Visual Studio 2026 with the .NET desktop, C++
(with the Clang component) and UWP workloads, the Windows 11 SDK 26100, Rust through rustup, the
.NET SDK, CMake 4.4+ and PHP for TDLib. `Bootstrap.ps1` does the rest once: submodules, vcpkg, the
TDLib patch and build for both targets, and the WinUI XAML fork into `Libraries/winui`. Run again,
it rebuilds only what changed; `-WhatIf` shows what it would do. The first run takes hours.

- **The app's solution is usually open in Visual Studio, and the maintainer builds and runs the
  app.** Don't build it unless asked, and never just to check that edits compile: check the files
  you changed instead (below), and say what was and wasn't built. Writing `Telegram.csproj` makes
  Visual Studio reload the project and close its documents, unsaved ones included: say so before
  you edit it, or a big shared file such as `Generic.xaml`. Keep its bytes as they are (CRLF, no
  final newline).
- **Build through the solution, with Visual Studio's MSBuild** (found through `vswhere`), never the
  `dotnet` CLI and never the project file alone. A project built outside its solution has no
  `$(SolutionDir)`, so the native projects write their `.winmd` to the wrong place and the app gets
  a stale projection without an error; the natives also pick their flavour from the solution name.
  A standalone native `msbuild` needs `-p:SolutionDir=<repo root>\`.
- **WinUI:** `Telegram.WinUI.slnx`, Debug|x64, or the "Telegram.WinUI (Unpackaged)" launch profile.
  `Build.WinUI.ps1` makes the release msixbundle (`-Unpackaged` for the zip and installer).
- **UWP:** `Telegram.slnx`. Built by hand, Debug|x64 must match Visual Studio exactly, or nothing is
  incremental and the natives rebuild: `MSBuild Telegram.slnx -t:Telegram -p:Configuration=Debug
  -p:Platform=x64 -p:GenerateAppxPackageOnBuild=false`. `Build.ps1` makes the release package.
- Release runs the AOT or .NET Native link and the analyzers, and takes many times longer than
  Debug. But a Debug build proves nothing about either: WinUI Debug turns the CsWinRT AOT optimizer
  and its warnings off, and UWP Debug is JIT CoreCLR. Trimming, reflection and timing questions are
  answered in Release.
- A failing build is still a compile check of your own edits: Roslyn reports every error, so if
  the only ones are in files you did not touch, yours are clean. An up-to-date build compiles
  nothing and proves nothing.
- The native projects use `packages.config`, so restores need `-p:RestorePackagesConfig=true`; the
  drivers pass it. After a package leaves `vcpkg.json`, the first native build fails with MSB3030
  on its DLLs; the second passes.
- **Never rebuild a released version.** `Build.WinUI.ps1` refuses when outputs for the manifest's
  version exist, because a release's NativeAOT PDB cannot be made again: never pass `-Force`
  unasked, and send measurement builds elsewhere.
- **Never uninstall a dev package to update it**: `Remove-AppxPackage` deletes its LocalState, and
  the login with it. A loose registration picks up new binaries on relaunch. There are separate
  package identities per flavour and layout, all signed with `Telegram_TemporaryKey.pfx`.
- A TDLib change that bumps its database version migrates `db.sqlite` for good. Say so before it
  reaches a real install, and back up the account's LocalState with the app closed.

### Checking a change without building the app

Compile only the files you changed, once per flavour, with the SDK's `csc.dll` through `dotnet`,
`-noconfig`, the output in a scratch folder:

- **WinUI:** references from `Telegram/obj/winui/x64/Debug/<tfm>/win-x64/XamlCompiler.RealBuildPass2.input.json`
  (`ReferenceAssemblies`) plus that folder's `Telegram.dll`; add `GlobalUsings.WinUI.cs` and
  `CsWinRT.cs`; define `WINUI3;CSWINRT3_0;NET9_0_OR_GREATER` and the rest of the project's symbols.
- **UWP:** references from `Telegram/obj/x64/Debug/DesignTimeResolveAssemblyReferencesInput.cache`
  plus `Telegram.exe`; add `CsWinRT.cs` and `Storage/StorageAliases.cs`; define
  `NETFX_CORE;WINDOWS_UWP`.

Types in both your sources and the referenced app assembly clash, so compile in small groups; XAML
code-behind needs its `.g.i.cs`. Prove the check is live with a probe file holding a deliberate
error. It does not compile XAML. For C++, `cl /Zs` on one file against
`vcpkg_installed\<triplet>\<triplet>\include` and the project's `Generated Files` takes seconds; it
covers neither the IDL nor linking, and an IDL change needs a real native build.

### When a change is finished

A change is finished when it compiles on:

1. WinUI with CsWinRT 3 (the default),
2. UWP (`Telegram.csproj`),

and behaves on both. Green on UWP proves nothing about WinUI, and the other way round: WinUI's global
usings hide a `using Windows.UI.Xaml` that UWP needs, and CsWinRT 3 differs from everything else (see
below). WinUI also enforces the banned symbols list, which UWP does not check at all.

## Writing for both flavours

Both projects compile the same sources. Code is written against `Windows.UI.*` names, and
`GlobalUsings.WinUI.cs` (generated by `Telegram.WinUI.Rewriter`, never edited) remaps them onto
`Microsoft.UI.*` for WinUI. Code that differs goes in a file of its own or under `#if`:

- `*.WinUI.cs` and `*.Win32.cs` (desktop process: tray, notification icon, passkeys) build only on
  WinUI; `*.Uwp.cs` only on UWP. `#if WINUI3` for smaller differences.
- **Take WinUI's best path, give UWP the fallback.** When an API or a language rule differs, the
  shared code uses the better one (span overloads, newer APIs) and UWP gets an
  `#if !NET9_0_OR_GREATER` branch. Never rewrite shared code down to what UWP can do.
  `NET9_0_OR_GREATER` is not defined on `Telegram.csproj`, so `#if !NET9_0_OR_GREATER` is the UWP
  branch.
- **`Telegram.csproj` is not globbed.** It lists about 1,300 `Compile` and 470 `Page`
  entries by hand. A new file builds on WinUI and is silently missing from UWP: add it to
  `Telegram.csproj` too. Removing or renaming a file means editing the list as well.
- WinUI-only features (the AI assistant in `Services/Agent`, for one) are left out of
  `Telegram.csproj`, and shared files reach them only under `#if WINUI3`.

### UWP: the .NET Native constraints

UWP builds on .NET Native, so shared code may not use C# features that need runtime support it lacks:
**no default interface methods, no static abstract interface members.**

Its compiler (UTC) is a second constraint:

- **Never use the `field` keyword.** `LangVersion 14.0` accepts it and the build is clean, but UTC
  miscompiles the accessors. Declare the backing field by hand.
- **`Handler?.Invoke(...)` loads the field twice** under UTC: one load for the null check, one for
  the call. A `-=` from another thread in between hands the call a null delegate. An event raised or
  unsubscribed off its owning thread needs `Volatile.Read` into a local, or explicit `add`/`remove`
  over a private field.
- Records, positional ones included, are fine: they are sugar over an ordinary class.
- .NET Native trims what nothing names. A property reached only by name from C# (a `PropertyPath`,
  reflection) is removed in Release unless XAML markup or code names it: when you remove a
  `{Binding}` from XAML, search C# for the same name.
- Generic instantiations that cross the WinRT ABI (an `ItemsSource`, a boxed `object`) need an entry
  in the exposure manifest `CsWinRT.cs` on .NET Native and CsWinRT 2; a missing one fails at runtime
  with `E_INVALIDARG`. The TG1001/TG1002 analyzer flags them; regenerate the list from its output
  rather than editing by hand.
- `DisableRuntimeMarshalling` is on for WinUI and the Stub and deliberately off for UWP: every
  `DllImport` has a `LibraryImport` counterpart.
- Its base library is roughly netstandard2.0. Missing: `Math.Cbrt`, `string.Split(char, options)`,
  `Environment.TickCount64` (use `Logger.TickCount`), `AesGcm`, `RandomNumberGenerator.Fill`,
  `SHA256.HashData` (use WinRT crypto). Fine: `MathF`, `Math.Clamp`, `Span`, `stackalloc`.
- `GetType().Name` throws `MissingMetadataException` in Release: use a type switch, a literal or
  `nameof`. `Activator.CreateInstance` needs an rd.xml directive.
- `Span<T>` comes from System.Memory's netstandard asset, and indexing one element by element in a
  loop costs about ten times an array or pointer. Element-wise hot loops get arrays or pointers in
  the UWP fallback.
- WinRT property setters drop their HRESULT, so a rejected write is silent: read critical values
  back.
- A contended lock on the UI thread waits in a message-pumping wait, so a whole XAML tick can run
  inside it. Never block on a lock in recycle, `ContainerContentChanging` or layout paths; use
  `TryEnter`. WinUI has the same trap through CsWinRT's table lock.
- Fail-fast `0x00001007` is a native exception escaping a P/Invoke or COM boundary: no managed
  `catch` can stop it.

### WinUI: CsWinRT 3

**Hard rule: the WinUI flavour is CsWinRT 3, and every change must compile on it.** `TelegramCsWinRT`
in `Telegram.WinUI.Projection.props` defaults to `3`, and `2` (CsWinRT 2.3.1) is the opt-in
fallback. Never remove either path, and never change the default, unless Fela asks for it. Being
green on UWP or on `TelegramCsWinRT=2` proves nothing about 3. What keeps breaking it:

- `Point`, `Rect` and `Size` are `float` on 3 and `double` everywhere else. Build them from doubles
  with `(float)` casts, which compile on every flavour. On 3 they are fields, not properties, so
  `System.Text.Json` needs the converters in `GenerationService`.
- The stream and buffer extensions (`AsStream*`, `AsInputStream`, `IBuffer.ToArray`, `AsBuffer`)
  live in `Windows.Storage.Streams` on 3, not `System.IO` or
  `System.Runtime.InteropServices.WindowsRuntime`. `OpenStreamForReadAsync` and
  `OpenStreamForWriteAsync` do not exist on 3.
- **A `using` that looks unused on UWP may be the one CsWinRT 3 needs**, `using Windows.Storage.Streams`
  above all. Removing unused usings is a UWP-only cleanup that breaks 3. Gate a 3-only using in
  `#if CSWINRT3_0` so it is not mistaken for dead code.
- WinRT events are `System.EventHandler<,>` on 3, not `TypedEventHandler`: use the aliases in
  `Telegram/CsWinRT.cs`. Its other aliases are load-bearing too: without the binding provider,
  `{Binding}` throws even under the JIT.
- Code that differs goes under `CSWINRT3_0`, which the .NET SDK defines for the `.1` TFM revision.
- On 3, a `-=` that removes the last managed handler of a XAML event while XAML is raising it
  throws a null reference with no app frames (unsubscribing `Unloaded` from inside `Unloaded`).
  Keep such subscriptions for the owner's life.

Under CsWinRT AOT in general:

- Never pass an array of a non-fundamental value type where a collection is expected: use `List<T>`.
- A downcast to a projected type the app never names in C# throws `InvalidCastException`.
- LottieGen emits non-partial classes, and `AnimatedIcon.Source` then fails to parse: add
  `partial` after every generation.
- CsWinRT subscribes a WinRT static event once per process, on the first subscriber's thread. Use
  the app's `CompositionTargetImpl` and `FocusManagerImpl` (aliased from `CsWinRT.cs`).
- `REGDB_E_CLASSNOTREG` from activation means the DLL failed to load (a missing dependency or
  CRT), not a registration problem.
- C++/WinRT `get_weak()` on a composed managed control, handed to a longer-lived source, roots it
  for good. A control over a `Telegram.Native` base doesn't subscribe `XamlRoot.Changed`; it reads
  `XamlRoot.RasterizationScale` in layout.
- In `GlobalUsings.WinUI.cs`, a `global using X = T;` alias wins over a file's `using Namespace;`,
  and `global::Windows.X` skips the aliases and silently binds the UWP type. `Shapes` is not
  imported globally (its `Path` clashes with `System.IO.Path`): use the `XamlPath` alias.

### Windows 10

The minimum is 10.0.18362, and the app runs on Windows 10. WinRT members from
`UniversalApiContract` 12 and later exist only on Windows 11 and throw on Windows 10
(`InvalidCastException` on .NET Native): one such call once broke every start on Windows 10. Gate
them on the contract that introduced them, not on "is Windows 11".

### WinUI: no UWP app model

The banned symbols list `Telegram/BannedSymbols.WinUI.txt` fails the WinUI build (RS0030) on UWP
app-model APIs that bind, compile and then return null or throw: `CoreWindow`, `CoreDispatcher`,
`Window.Current`, `CoreApplication`, `ApplicationView`, the `GetForCurrentView` family and more. Each
entry says what to use instead: `DispatcherQueue` (the `Microsoft.UI.Dispatching` one, aliased),
`WindowContext`, `Window.AppWindow`, the `*Interop.GetForWindow` helpers. Read the list before using
any window, view or dispatcher API. The SDK's own `*Interop.GetForWindow` casts throw under
NativeAOT: use `Common/WindowInterop.WinUI.cs`.

On WinUI every window shares one UI thread; on UWP each secondary window has its own thread and
dispatcher. Code that reaches into another window goes through that window's
`WindowContext.Dispatcher`, and a rule that holds per thread on one flavour is false on the other.

`Window.Current` is on its way out, on both flavours: take the scale from
`XamlRoot.RasterizationScale`, the window handle from `WindowContext.GetWindowHandle(XamlRoot)`, the
compositor from `BootStrapper.Current.Compositor`, and pass a `WindowContext` down rather than
reaching for `WindowContext.Current`. Native code doesn't call `Window::Current()` either.

The WinUI process exits normally where UWP is terminated: a `static` or `thread_local` COM, D3D
or DComp object released at exit can hang in the driver, so skip the release once
`RtlDllShutdownInProgress()` is true. Its main window really closes when it goes to the tray, so
what hangs off it is torn down then. Remove handlers through the `WindowContext` captured when you
subscribed; looking it up again after close returns null.

### Package identity: only through the shims

**Hard rule:** nothing outside the shims touches the app model's identity. The WinUI flavour runs
unpackaged, and there these APIs bind, compile clean on every flavour and then throw `0x80073D54`,
"The process has no package identity", on whatever path first reaches them, which is rarely one
anybody ran unpackaged.

| Never | Always |
| --- | --- |
| `Package.Current.InstalledLocation` | `AppPaths.InstalledPath` |
| `ApplicationData.Current.LocalFolder` / `TemporaryFolder` / `LocalCacheFolder` | `AppPaths.LocalPath`, `TemporaryPath`, `LocalCachePath`, `LocalFolder`, `TemporaryFolder` |
| `ms-appdata:///local/...` | `AppPaths.GetLocalUri` |
| an `ms-appx:` font handed to Win2D | `CanvasFonts.CreateTextFormat`, `CanvasFonts.SetFontFamily` |
| `StorageFile.GetFileFromApplicationUriAsync` | a path under `AppPaths.InstalledPath` |
| `Package.Current.Id.*`, `Package.Current.SignatureKind` | `AppIdentity` |
| `ApplicationData.Current.LocalSettings`, `ApplicationDataSettingsStore` | `SettingsStore.Local` |
| `Package::Current`, `ApplicationData::Current` in C++ | `Telegram.Native/AppModelPaths.h` |

`AppPaths`, `AppIdentity` and `ApiInfo` are in `Telegram/Common/`. What exists only for a package
(secondary tiles, jump lists, `StartupTask`, background tasks, `AppInstance.GetActivatedEventArgs`)
is gated on `ApiInfo.HasPackageIdentity`, and the unpackaged side answers "not available" instead of
reaching for it. `ApiInfo.IsPackagedRelease` is a different thing: it means not Store-signed.

`Package.Current`, `ApplicationData.Current`, `GetFileFromApplicationUriAsync`, the WinRT file and
folder factories and `FileIO`/`PathIO` are banned on WinUI; the app reaches files through `FileItem`,
`FolderItem` and `FileItemIO` in `Telegram/Storage/`. A WinRT API that takes or returns a storage
object is converted at the call through `StorageEdge`. Only the shims suppress RS0030 (`WatchDog`
holds the one scoped exception, for `CoreApplication`); a new `#pragma warning disable RS0030`
anywhere else is a workaround, not a fix. A missing shim is added to `AppPaths` or `AppIdentity`
with both branches, never worked around at the call site. The rest of the table, `ms-appdata` and
C++ included, has no check at all.

Code from a branch forked before 2026-10-27, when the shims landed, is swept for all of the above
when it is rebased: the rebase applies cleanly and the build stays green, which is exactly how such
calls get back in.

### Native code (C++/WinRT)

- `Telegram.Native.vcxproj` takes its flavour from the `TelegramWinUI` switch (set from the
  solution name). A new component takes the same switch, names composition and XAML types through
  `UIFlavor.h` and the IDL's `UIComposition`/`UIXaml` macros rather than `Windows.UI`, and is added
  to `Telegram.WinUI.csproj`, `Telegram.WinUI.slnx` and the native step of `Build.WinUI.ps1`.
- Native projects pin `WindowsTargetPlatformVersion` to the apps' SDK; newer winmds are rejected
  (MSB3851) and the DLLs dropped.
- vcpkg autolink is off: libraries are linked explicitly in `Directory.Build.targets`.
- Rust libraries are dependencies of the one `telegram-rust` crate in `Telegram.Rust/`, never a
  second staticlib: two Rust standard libraries collide at link (LNK2005).
- Native callbacks (tgcalls, WebRTC, Rust) arrive on foreign threads. No exception may escape a
  native render thread, dispatcher callback or Rust callback. Don't add locks around WinRT event
  members in the VoIP managers: that brings back a known UI/tgcalls deadlock.
- A TDLib bump rebuilds both `tdjson` targets (`Libraries\tdjson\build.ps1 -target uwp,windows`),
  never only `uwp`.
- WinUI ships a fork of `Microsoft.ui.xaml.dll` (UnigramDev/microsoft-ui-xaml, pinned in
  `Bootstrap.ps1`, built into `Libraries\winui`). A bug inside XAML may already be fixed, or be
  caused, there: compare with the fork, not only stock WinUI. Some APIs, `RenderCallback` for one,
  exist only in the fork and return false elsewhere.

## Code

### Performance and memory come first

This is a messaging client whose hot surfaces (message text, the chat list, layout) are
instantiated and re-rendered constantly, so **performance and memory footprint take precedence**
over brevity or convenience. Measure on the WinUI flavour; UWP is not measured or tuned.

- **Don't allocate on hot paths.** No per-call `List`, array, closure or LINQ in rendering, layout
  (`MeasureOverride`/`ArrangeOverride`) and per-item or per-frame code. Reuse fields, do single
  passes, prefer `struct`, `Span` and index ranges over intermediate collections.
- **Add fast paths for the common cases**, and an early out when the input is unchanged
  (reference equality on a cached model object), so a re-render does no work.
- **Reuse expensive objects** (XAML controls, inlines) through the existing pools rather than
  re-creating them, and release them back on teardown. A pooled object comes back with its previous
  owner's properties: reset all of them.
- Don't realise composition objects eagerly in rows or messages: every node is updated on every
  frame. Build them on first use.
- Per-frame work joins the window's frame flusher (`AnimatedImageLoader.IFrameTarget`), not
  `CompositionTarget.Rendering`, which runs at the display's refresh rate.
- `FormattedTextBlock` uses XamlDirect on purpose, with measured costs. Don't "simplify" it without
  measuring again.
- On a hot path, favour the cheaper option over the clearer one, and say why in a short comment.
- When a path is slow, cut its cost; don't hide or reorder the delay. For a lag report, build a
  frame-time meter on the thread the work runs on first, with a switch per suspect.
- Measure the rate as well as the cost per call: most app paths are bounded by XAML realisation or
  the single TDLib thread, while per-frame rendering and layout are the real hot paths. A
  benchmark's ratio is an upper bound on what the app gains.
- A C# `+=`/`-=` on a XAML element costs microseconds and kilobytes under NativeAOT, a C++/WinRT one
  almost nothing. On recycling paths subscribe once for the control's life, or from C++.
- `if (x.Text != text) x.Text = text;` is worse than the assignment: properties already skip equal
  values, and reading one back costs. Chase the allocation that builds the value instead.
- Never `GC.WaitForPendingFinalizers()` on the UI thread: releases marshal back to it and it
  deadlocks.

### Event handlers: never a lambda

Always subscribe an event to a **named method**, never a lambda or anonymous delegate:

```csharp
// NO: cannot be unsubscribed, and leaks the subscriber with its whole object graph
_root.Unloaded += (s, e) => StopWatchingFocus();

// YES: removable with -=
_root.Unloaded += OnUnloaded;
...
private void OnUnloaded(object sender, RoutedEventArgs e) => StopWatchingFocus();
```

A lambda is a fresh delegate instance that `-=` can't remove, so the handler is never detached and
the subscriber lives as long as the event source: for the whole session with a static event
(`FocusManager.GotFocus`) or another long-lived source. Pair every `+=` with a `-=` on teardown
(`Unloaded`, `Detach`, `Dispose`).

### Awaits: never inside a condition

**Hard rule:** an `await` never sits inside an `if`, `while`, ternary or pattern test. Await into a
local on its own line, then test the local:

```csharp
// NO
if (await _clientService.SendAsync(new GetChatsToPostStories()) is Td.Api.Chats chats)

// YES
var response = await _clientService.SendAsync(new GetChatsToPostStories());
if (response is Td.Api.Chats chats)
```

The `Td.Api.` qualification is not the problem: `Chats` and `Users` clash with the
`Telegram.Views.Chats` and `Telegram.ViewModels.Users` namespaces, so the codebase qualifies them.

### Comments

Write a comment only when it tells the reader something the code cannot: why a choice was made
(above all where the obvious alternative is wrong), a constraint from outside the file (an API
contract, a platform quirk, upstream behaviour), a trap (ordering that matters, a race, something
that looks removable and is not), or why something is deliberately absent.

Don't restate the next line, narrate the edit (a rename, a move, an added guard), or explain the
change to a reviewer: that belongs in the commit or the PR. One sentence beats a paragraph; if it
takes more, make the code clearer. XML docs are comments too, held to the same rule. Comment volume
must not grow with how long the work took. When unsure, leave it out.

### Style

- Name things in the codebase's own vocabulary: look at what the neighbours call the same idea.
- Add a `using` rather than qualifying a type inline, except where names clash (above).
- No tuples in public APIs; a small record or struct instead.
- `_current` and `Current` name a singleton, nothing else.
- Bind a pattern variable (`is T { … } t`) rather than casting.
- Adding something never removes something else or moves a default unasked. Keep the existing
  look unless the task is to change it.

### Files: line endings and encoding

Text files are **CRLF** in the working tree (`* text=auto`, `core.eol=native`). A file written LF
still commits clean, because git normalises it, so `git diff` won't show it, but the tree ends up
mixed. Convert to CRLF after writing a file, and check with `git ls-files --eol | grep w/lf`,
skipping rows marked `eol=lf` or `-text`. Tools such as `sed -i` strip CRLF.

The exceptions are pinned in `.gitattributes`: `Telegram/Strings/en/Resources.xml` and
`Libraries/vcpkg-ports/**` are LF (vcpkg applies patches with `git apply`). Leave them LF.

`.cs` files are inconsistently encoded: some carry a UTF-8 BOM, some do not. A new file matches its
siblings, and a scripted rewrite compares the first bytes with `git show HEAD:<path>` and restores
the BOM to match. Scripts that write text must say UTF-8 explicitly: Python on Windows writes cp1252
by default.

## XAML

- Attached properties that position an element in its parent (`Grid.Row`, `Grid.Column`,
  `Grid.RowSpan`, `Canvas.Left` and so on) go **last** in the attribute list. New attributes go
  before them.
- **Never read `FrameworkElement.Width` or `Height` to get a size.** They are the requested size,
  `NaN` unless something set them. Read `ActualWidth`/`ActualHeight` or `ActualSize`, and expect 0
  before the first layout. Assigning them is fine. Inside layout the same trap has a second form:
  the size `base.MeasureOverride` returns is the content's, before `MinWidth`, `MinHeight` and
  `Margin`; the size the element really gets is `ArrangeOverride`'s `finalSize`.
- Lay out on the 4 px grid.
- Resources belong in XAML. Don't look up theme resources from code-behind; a style's `TargetType` must match the element it is applied to.
- A template part's brush set from code is a local value: clearing it does not bring the theme
  resource back.
- Nothing derives from a WinUI 2 (MUXC) control: a managed subclass of one dies in two halves.
  C++/WinRT controls in `Telegram.Native` store `winrt::event_token`, never `auto_revoke`: once a
  managed subclass owns one, its destructor runs on the finalizer thread.
- `Loaded` and `Unloaded` are posted asynchronously and can arrive out of order: never keep
  `IsLoaded` as state. `Unloaded` also runs for detaches that come back, so permanent teardown
  belongs where the element is discarded.
- `x:Bind` function bindings aren't called when an argument is null, and the target keeps its old
  value. The generated `Update_` methods have no `try`, so one throw strands every later binding:
  read the generated `*.g.cs` under `obj`. A XAML file naming a handler its code-behind lacks can
  leave a `.g.cs` with no `Connect`, so every `x:Name` field is null while the build succeeds.
- Never read an object back out of a XAML property and cast it (`(RotateTransform)RenderTransform`
  defaults to a `MatrixTransform`): keep a typed field for what you created.
- A custom `DependencyProperty` whose value is not a `DependencyObject` is stored unowned and can
  die: never write an unchanged value, and keep high-rate internal state in a CLR field. For the
  app's own properties, use a `PropertyChangedCallback` and a CLR event rather than
  `RegisterPropertyChangedCallback`, which races the GC.
- Give every `RadioButton` its own `GroupName` before any `IsChecked` write: unnamed ones share one
  app-wide group, and a member in a dead tree fails the walk.
- Layout: never invalidate measure, change the tree or read measure inputs from `ArrangeOverride`;
  post instead. A virtualizing list never takes its height from its own content. Sizes reaching the
  chat history stay on multiples of 4. A scale change re-measures everything: compare
  `XamlRoot.RasterizationScale` in layout rather than subscribing `XamlRoot.Changed`.
- XAML owns an element's visual (`Offset`, `Opacity`, `Scale`): composition writes to those are
  overwritten. Move it with `SetIsTranslationEnabled` and `Translation`, and give an animated
  element no local XAML value for them. A `ThemeShadow` on an element that also uses
  `Translation` breaks hit testing of its children. A non-zero `CornerRadius` clips child visuals.
- A collapsed control still costs its memory: collapse only parts most rows show, and load rare ones
  with `x:Load` or on demand.
- `ModalPopup` is the whole window: never set its `Width`, `MinWidth` or `RequestedTheme`; size and
  theme its content.
- Desktop input, not phone gestures: menus open only through `ContextRequested`, drags start past
  the 8 px slop, `PointerPressed` ignores other buttons than the left, and nothing moves unless the
  user moved it.
- Accessibility: name list rows with `AutomationProperties.SetName(args.ItemContainer, …)` in every
  phase, and clear it on early returns; decorative children get `AccessibilityView="Raw"`. A screen
  reader is detected with `AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged)` at the
  site, never cached.
- Settings pages: no `RelayCommand` (an `X_Click` calls a view model method); context menus are built
  on demand in `ContextRequested`, every item with an icon; labels are Title Case, hints and errors
  sentence case; a confirmation has a real title, never the app name.

## How the app is put together

The codebase map has the detail; these are the rules that hold across it.

### TDLib

- `ClientService.Send`/`SendAsync` is the only way to TDLib.
- Results and updates arrive on one TDLib thread shared by every account. `EventAggregator.Publish`
  calls subscribers synchronously on it, so anything that touches UI marshals to the right
  dispatcher. File updates go through `UpdateManager`, not the aggregator; unsubscribe with the
  same weak anchor you subscribed with, or nothing is removed.
- Never make a synchronous TDLib call from a TDLib callback, and never block on a TDLib reply while
  holding a lock its update path needs: both deadlock.
- `SendAsync` resumes on the thread that awaited it, the UI thread in a view model. A theory that
  code runs off-thread after it has to name what moved it.
- TDLib strings cross as `HSTRING` and are never null, only empty: test with
  `string.IsNullOrEmpty`. A field is nullable only where `td_api.tl` says "may be null"; check before
  adding `?.`. The generator drops bot-only parameters, so constructors can have fewer arguments
  than the schema.
- TDLib persists the conversion strings of generated files and resumes generation at every start,
  so whatever a conversion string names must resolve in a fresh process: never in-memory state.
- Before changing what an identity is (a conversion string, a cache key, a file id), list
  everything keyed on it. To decide whether an action is allowed, reuse the check the UI already
  makes rather than raw `CanBe*` flags.
- Downloads for streaming never ask for a limit above TDLib's resource cap (2 MB, 16 MB with
  Premium), or it cancels parts on every seek.
- `NotificationsService` drops notifications while the connection state is `Updating`, on
  purpose: it prevents a flood after catch-up. Never "fix" it.
- The generated `Td.Api` code is not checked in; read it under `obj/<config>/<tfm>/generated/`
  after a build. `td_api.tl` comes from `Libraries/tdjson`; local edits to it are redone after every
  export.
- TDLib lists are `Vector<T>`: read-only, with one shared `Empty` per type. Pass arrays in and
  expose `IReadOnlyList<T>`; build request arguments with `MutableVector<T>`; never mutate a parsed
  list. Field-less types (`Ok`, `TextEntityTypeBold`, …) parse to one shared instance: give them no
  state.
- Check TDLib's schema before fetching anything from a server: there is usually a method for it.
  Files are reached by their local path (`file.Local.Path`) once downloaded.
- App-made types that look like TDLib's go in `Telegram/Td/Api/`.

### Sessions, view models and services

- Per-account objects come from the session's resolver, generated from `[GenerateResolver]` in
  `Services/Session.Registrations.cs`. A view model missing from its `Instances` list resolves to
  null, silently. `Resolve<T>()` builds a new instance on every call; only `Singletons`/`Globals`
  are shared. A few services are app-wide statics outside it (`AppSettings`, `*.Current`).
- Pages and popups get their view model through the switch in `App.ViewModelForPage`.
  `session.Resolve<VM, TDelegate>(page)` also sets `Delegate`: the delegate interfaces in
  `ViewModels/Delegates/` are how a view model pushes frequent updates straight to its page. A
  page nulls `ViewModel.Delegate` in `OnNavigatedFrom`.
- Settings come in two tiers: `AppSettings` (process-wide) and `SettingsService` (per account, over
  `ISettingsStore`, with typed groups in `Services/Settings/`). Never `ApplicationData`; use
  `SettingsStore.Local`.

### Pages and navigation

- Every navigated page derives from `NavigationPage`, directly or through `HostedPage` (detail pane
  or a window with a header), `CorePage` (the root frame) or `ProfileTabPage`. Never a stock `Page`
  or `Frame`. Motion and lifetime are set in the constructor (`Transition`, `Retention`).
- Navigate through `NavigationService` and its extensions, never `Frame.Navigate`. Overrides take
  `Telegram.Navigation.Services.NavigatedEventArgs`, not the XAML ones.
- Navigating to a page of the type already shown reuses the instance: **per-instance state must
  reset.** `ChatView` is one instance for the account, re-pointed at every chat.
- Every modal popup derives from `ModalPopup`. Popups stack: never hide one to open another and
  show it again. A popup opened from one shown with `ShowQueuedAsync` uses `ShowAsync` or a nested
  variant, or it waits for its parent to close. Size them with `ContentMinWidth`/`ContentMaxWidth`.

### Lists and recycling

- A `ListView` takes **one change notification per item**: no multi-item adds or removes, and a
  `Reset` drops every container. Use `DiffObservableCollection` for changes.
- Cells and message parts are recycled, never built per item: one instance is updated through
  narrow `Update*` methods, so a new field needs every update path or stale data shows. In
  `ContainerContentChanging`, return early on `args.InRecycleQueue`.
- `MessageContentRecyclePool.Put` needs `IContent.Recycle()` first, and reuse is decided by
  `IsValid(content, primary)`, not by type.
- Async image pipelines check their generation after every await before assigning; a decode size
  needs its `XamlRoot`, or WinUI decodes at scale 1.
- After any await in a list handler, look indices up again: the collection may have moved.
- `ChatHistoryView` handles containers in phase 0, so a container has no `Content` or
  `DataContext`: get the message with `ItemFromContainer`. Never `Recycle()` from `Unloaded`:
  containers are prepared only in `ContainerContentChanging`. The chat history's
  `ChoosingItemContainer`/`ContainerContentChanging` is the most delicate code in the app.
- A `Recycle()` override resets everything its update sets only conditionally.

### Media and calls

- Playback is the app's own ffmpeg engine behind `AsyncMediaPlayer`; `MediaPlayerElement` is not
  used. Players own an `AsyncMediaPlayer` and a `SwapChainPanel`, unsubscribe every handler before
  `Close()`, and the UI thread never calls into the engine for position or duration.
- One reader per file reaches TDLib through the file read lease in `ClientService.Files.cs`; a
  read callback returns -1 on close or timeout, never 0, which means end of media.
- Call teardown never runs on the TDLib thread, and group calls stop off-thread, outside the
  manager's lock.
- `windows.voipCall` and `oneProcessVoIP` in the manifest are both required.
- Never trust "it falls back if it fails" for a vendor codec: hardware transforms can fail-fast the
  process.

### Theme, composition and drawing

- `Theme.Current` is per window. Theme brushes are recoloured in place, never replaced: shared
  identity is what repaints a theme switch. Never enumerate or write MUXC's theme dictionaries.
- Get the compositor from `BootStrapper.Current.Compositor`, not from an element's visual.
- `Direct2D.Current` is per thread: one device per window. Never mix devices; surfaces are
  redrawn on device replacement, not recreated. Drawing belongs to the UI thread.
- A `CompositionObject` belongs to the compositor that made it, and on UWP every window has its own:
  a static one crashes in a second window. Keep them per thread, created lazily.
- Every composition node is updated on every XAML frame. `GetElementVisual`,
  `SetIsTranslationEnabled` and `SetElementChildVisual` each create a permanent one, so call them
  on first use, never in `OnApplyTemplate`. `Translation` exists only after
  `SetIsTranslationEnabled`: reset and recycle paths touch it only on parts where it was enabled.
- A composition animation is a template: create it once and reuse it. Only `StopAnimation` or
  `Dispose` stops one; collapsing, unloading or dropping the field leaves a `Forever` animation
  running, and on WinUI any endless animation keeps the compositor drawing whole frames. Never loop
  a `PathKeyFrameAnimation`: they leak. A malformed expression fail-fasts the process at commit.
- `RequestCommitAsync` and drawing belong to the UI thread; from another thread they fail-fast on
  reentrancy. Anything pushing frames from a worker needs backpressure and stops while its window
  is hidden, because the compositor keeps every undelivered update.
- Express durations in time, never frames.
- The graphics layer is C++/WinRT in `Telegram.Native` (surfaces, `DirectTextLayout`, the 3D
  scenes): search it before concluding something is missing. Win2D: `GetSharedDevice()` is the
  window's device, UI thread only; never mix objects from different devices; cache a
  `CanvasTextLayout` rather than drawing a string with a packaged font each time.
- Never put a performance claim in a comment without its number and how it was measured.
- Icon font codepoints are append-only (about 760 literals in XAML reference them); regenerate the
  font with `Tools/IconFont`. `Assets/Icons/*.cs` are LottieGen output: regenerate, never hand-edit.
- Theme defaults are edited in `Services/Theme/ThemeDefaults.cs` and packed with
  `Tools/ThemeDefaults`; never prune a row because it equals the framework's value, or that key
  falls back to a brush that never updates.

## Strings

`Telegram/Strings/en/Resources.xml` is the only file to edit. `Telegram.Generators`'
`ResourcesGenerator` reads it and emits `Strings` (the `R` constants and a property per key) and
`LocaleFallback`, the English text keys fall back to when the cloud language pack has no answer.
Neither is checked in. Never add a string by adding a property to either. In code use
`Strings.Key`, in XAML `{CustomResource Key}`.

Strings come from the Telegram language pack. Taking existing wording is always preferred to
inventing one: find it in the live export of the pack's `android` target
(<https://translations.telegram.org/en/android/export>; `Tools/AndroidStrings/sync.py` fetches it
with `sync.fetch('android', True)`, run as `python -X utf8`), never from a stale local copy such as
that folder's `strings_en.xml`. Only write a new
string when it is genuinely missing, and follow the naming of the neighbours of the feature you are
working on rather than any global scheme.

Format, inherited from the pack: `\n` is escaped, `**bold**` marks emphasis, `un1`/`un2` are the
placeholders. Plurals are separate `_one`/`_other` entries read through
`Locale.Declension(Strings.R.<Name>, count)`. A key missing from the pack is looked up again on every
read, so don't read strings in per-row code that doesn't show them.

Strings that are not final go in one block at the end of `Resources.xml`, under a
`<!--NOT FINAL: …-->` comment saying what they are for. Strings for features only this app has are
final when they arrive and sit with their neighbours. Never pass several `Strings.X` to a method
that picks one: each is looked up. Choose with a ternary or a switch.

No `Resources.resw` ships text, `en` included: they hold only `AppDisplayName` and `AppName`, so
Windows knows the languages. Never put a string in one, and never add a language by hand:
translations arrive through their own pipeline.

## Running and checking

- The app needs `Constants.Secret.cs` and a logged-in account; the maintainer's working copy is
  logged in. **App launches and UI drives go to Windows Sandbox, never the maintainer's desktop**,
  and never inject system input (`SendInput`, `SetCursorPos`): the Sandbox client moves the host's
  real cursor. Drive the app in process, through UI Automation or test entry points. Sandbox has
  animations off, so turn them on before testing a transition. For ordinary app work, write the
  change and say exactly what to look at: the maintainer builds and tests it.
- When you can't run something, say what you checked and what you didn't. "Compiles" is not
  "works", and a build that wasn't run is not a pass.
- After a native-only change the app folder can keep the old `Telegram.Native.dll`: compare hashes
  before reading a run, and put one value in the output that proves the new code ran.
- Run diagnostics and repros yourself rather than asking for them, give a repro a switch to start
  in, and read the newest logs yourself: the app writes `LocalState\app_log.txt`, TDLib
  `tdlib_log.txt`. Store builds keep only Warning and above.
- When a bad state reproduces (a leak, a runaway, a hang), take a full dump first, then probe.
- A diagnostic shipped to users only reads; it never changes anything the user can see.
- A crash is proven from the OS record (the dump, the Application event log), not from a guess at
  a stack. On .NET Native, identical-code folding gives frames the names of unrelated methods:
  trust file and line over the symbol. The `crash-triage` skill covers the production crash
  pipeline; the `changelog` skill writes the channel's changelog.
- `MockClient` (Debug only) is a fake TDLib that answers from a scenario file, for screenshots.

## Judgement

- **Fix the cause.** A crash in layout or a callback is a broken invariant: find it, don't
  null-guard it away. A fix PR names the faulting caller before it adds a guard.
- **Odd-looking code usually buys something**: a pass count, a thread affinity, an invariant. Name
  what it buys before replacing it. A refactor needs a real benefit (correctness, speed, memory),
  not tidiness.
- **Fix bugs you find in passing**, in the same change, and say so.
- **A port is the reference's logic**: its behaviour, rules, strings and API calls, while sizes and
  layout come from the nearest Unigram page. List every old condition you kept as still owed.
  Parity includes animations.
- **A design proposal is for discussion,** not a commission: wait for a go-ahead. A rule the
  maintainer states is a decision: implement it, don't list it as open. Open questions are decided
  by what a shipping product needs.
- **Anything that narrows what was asked for is a decision** to raise, above all on hot paths:
  never a quiet scope cut.
- Verify, don't recall: check an API's contract in the SDK's IDL, read the layer that owns a lock
  or a lifetime before asserting a race, and read the source rather than trusting a note. When
  lifting code out of a `try`, find out what the `catch` was hiding; never wrap a UI flow in a bare
  `catch { }`.
- Search `Telegram/Common/` before writing a helper; a wrapper over a framework static lives in
  `Telegram/Shims/` under the framework's namespace.

## Before you finish

- It compiles on WinUI (CsWinRT 3) and on UWP, and new files are in `Telegram.csproj`.
- No banned or identity API outside the shims, no lambda subscription, no `await` in a condition,
  no `field` keyword.
- Hot paths still allocate nothing new.
- Line endings CRLF (LF where pinned), BOM matching the siblings.
- No other client named (grep your diff for their names and paths), no `.md` staged, nothing of
  anyone else's in your commit.
- The map section you changed the meaning of is updated, with its `verified=` SHA.
