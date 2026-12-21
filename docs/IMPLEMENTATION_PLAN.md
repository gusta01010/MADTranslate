# Implementation Plan — FFXIV Outgoing LLM Chat Translator

Each phase produces a testable milestone so core logic is verified before hooking into the live FFXIV client.

---

## Phase 0: Repository & Solution Scaffolding
**Goal**: Create a clean, buildable `.NET 10` solution with `Dalamud.NET.Sdk/15.0.0` and an xUnit test suite.

- [x] Add `.gitignore` and `nuget.config` (ignoring `bin/`, `obj/`, `.vs/`, `Dalamud.NET.Sdk/`).
- [x] Create `TcheTranslate.sln` with:
  - `src/TcheTranslate.Core/TcheTranslate.Core.csproj` (`net10.0`)
  - `src/TcheTranslate.Plugin/TcheTranslate.Plugin.csproj` (`Dalamud.NET.Sdk/15.0.0`)
  - `tests/TcheTranslate.Tests/TcheTranslate.Tests.csproj` (`net10.0`, xUnit)
- [x] Create `TcheTranslate.json` manifest.
- [x] Implement minimal `Plugin.cs`, `Configuration.cs`, and a `/tche` slash command opening the initial `ImGui` settings window.
- [x] **Verification**:
  - `dotnet test` passes (`1/1` passed).
  - `dotnet build` compiles `TcheTranslate.dll` with `0 warnings, 0 errors` against Dalamud `15.x`.

---

## Phase 1: Core LLM Engine & Failover
**Goal**: Build and verify the pure C# LLM translation pipeline independently of FFXIV.

- [x] Define `TranslationRequest`, `TranslationResult`, `ChatChannel`, and `ILlmTranslationProvider`.
- [x] Implement `GlossaryPromptBuilder` (concise FFXIV-aware system prompt enforcing output-only translation, anti-echo, casing/energy preservation, and `⟦n⟧` placeholder preservation).
- [x] Implement `OpenAiCompatibleProvider` (`POST {BaseUrl}/chat/completions`, configurable Base URL, API Key, Model, Temperature, Timeout — supports OpenAI, NanoGPT, Groq, OpenRouter, DeepSeek, LM Studio, and Ollama `/v1`).
- [x] Implement `TranslationService` (primary LLM → optional auto-failover to fallback LLM). *(Note: the initial in-memory LRU cache was intentionally removed after real-world outgoing logs showed `0` cache hits across `20` live messages, ensuring every message reflects the latest prompt, glossary, and model.)*
- [x] Write xUnit tests with mocked `HttpMessageHandler` covering serialization, quote/delimiter stripping, HTTP 429 handling, URL normalization, whitespace no-op, and failover.
- [x] **Verification**:
  - All unit tests pass (`36/36` total across Phases 1 & 2 in `158 ms`).

---

## Phase 2: Outbound Command Parser & UTF-8 Sanitizer
**Goal**: Ensure every FFXIV chat input is classified accurately and never breaks game chat limits.

- [x] Implement `OutboundCommandParser`:
  - Recognize chat prefixes (`/s`, `/p`, `/fc`, `/a`, `/sh`, `/y`, `/t First Last@World`, `/r`, `/l1`–`/l8`, `/cwl1`–`/cwl8`, `/n`, `/em`).
  - Pass through all non-chat commands (`/ac`, `/macro`, `/echo`, `/gpose`, `/tche`, etc.) and empty-body channel switches (`/p`, `/fc`) untouched.
  - Handle instant bypass prefix both at the start (`!raw /p o/`) and after a channel command (`/p !raw o/`).
- [x] Implement `Utf8ChatSanitizer`:
  - Strip `\0` and control chars, collapse `\r`/`\n`/`\t` into single spaces.
  - Enforce FFXIV's 500-byte UTF-8 ceiling on valid Unicode `Rune` boundaries while accounting for command prefix byte length.
  - Add configurable `NormalizeForFfxivFont` (`Configuration.NormalizeForFfxivFont`, default `true`) to compose NFD accents (`e`+`́` → `é`) and convert unsupported Latin Extended-A/B glyphs (`ĉ` → `c`, `ĵ` → `j`, `ł` → `l`, `ş` → `s`, smart quotes/dashes/ellipsis) so FFXIV's `AXIS` font never renders `=` missing-glyph boxes, while keeping Latin-1 and Japanese intact.
- [x] **Verification**:
  - Unit tests cover all slash command variants, tells with `@World`, non-chat commands, bypass prefixes, and multibyte UTF-8 truncation (`ç`, `あ`, `😀`).

---

## Phase 3: Outbound Interception & Automatic Re-Injection (`ProcessChatBoxEntry`)
**Goal**: Complete the core Player → World loop inside FFXIV.

- [x] Implement `OutboundChatHook` using `IGameInteropProvider.HookFromAddress` on both `ShellCommandModule.MemberFunctionPointers.ExecuteCommandInner` `(ShellCommandModule*, Utf8String*, UIModule*)` and `UIModule.MemberFunctionPointers.ProcessChatBoxEntry` `(UIModule*, Utf8String*, nint, bool saveToHistory)`.
- [x] Guard against disabled plugin state, null pointers, in-game macro execution (`RaptureShellModule.Instance()->MacroCurrentLine >= 0`), and re-entrancy (`_isSendingTranslated` inside `try/finally`), re-injecting through the matching intercepted `Original` entry point.
- [x] Suppress original raw send when a translatable message is detected and dispatch async LLM translation off-thread via `Task.Run`.
- [x] Marshal translated result back to the main thread via `IFramework.RunOnFrameworkThread`, allocate native `Utf8String.FromString`, call `SanitizeString((AllowedEntities)0x27F, null)`, invoke `Original`, and free via `Dtor(true)`.
- [x] Implement configurable failure policy (`NotifyOnly` via `IChatGui.PrintError` vs. `FallbackSendOriginalOnError`), optional local chat preview, and a **"Test Translation"** button in `ConfigWindow`.
- [x] Implement dedicated daily file logging (`DailyFileLogger` in `Core/Logging`) writing to `%APPDATA%\XIVLauncher\pluginConfigs\TcheTranslate\logs\tchetranslate-YYYY-MM-DD.log` with retention cleanup, secret redaction (`Bearer`/`sk-...`), privacy-safe metadata-only default (`LogMessageContents = false`), UI controls, **Open Log Folder** button, and 7 unit tests.
- [x] **In-Game Verification**:
  - Loaded `src/TcheTranslate.Plugin/bin/x64/Debug/TcheTranslate.dll` in Dalamud `15.0.4.3`.
  - Verified **Test Translation** (`2366ms–3078ms`) and **13 consecutive live outbound `/say` translations** via `ShellCommandModule.ExecuteCommandInner` across English, Japanese, Korean, and Spanish/Esperanto with zero errors, zero frame drops, and zero hook loops (`1471ms–29718ms` depending on upstream LLM latency).

---

## Phase 4: `SeString` Preservation, Glossary & Rolling Context
**Goal**: Make translations FFXIV-native so links, macros, and gaming terms survive intact.

- [x] Implement `TextMacroMasker` (`<t>`, `<pos>`, `<flag>`, `<item>`, `<quest>`, `<status>`, `<pf>`, `<map>`, `<mo>`, `<1>`–`<8>`, `<se.1>`–`<se.16>`, `<recast.*>`, markers) with `startIndex` chaining, whitespace-tolerant restore, dropped-token safety append, and macro-only pass-through detection.
- [x] Implement `SeStringMasker` in `Plugin/Game/` parsing raw `Utf8String->AsSpan()` bytes, grouping clickable links (`ItemPayload`, `MapLinkPayload`, `PlayerPayload`, `QuestPayload`, `StatusPayload`, `PartyFinderPayload` through `RawPayload.LinkTerminator`) and standalone payloads (`AutoTranslatePayload`, icons), and restoring cleanly within FFXIV's 500-byte encoded limit via `Utf8String.FromSequence` + `SafeChatEntities` (including `Payloads` `0x40` and `CJK` `0x400`).
- [x] Implement `OutboundContextBuffer` (rolling last `N` outbound messages per channel) and wire custom FFXIV glossary + custom system instructions into `OpenAiCompatibleProvider`.
- [x] Implement `ChatLinkSnapshot` in `Plugin/Game/` capturing/restoring transient `AgentChatLog` link state (`LinkedItem`, `LinkedItemName`, `ContextItemId`, `LinkedQuestId`, `ContextStatusId`, `LinkedPartyFinderId`) across async translation so linked `<item>`/`<quest>`/`<status>`/`<pf>` stay clickable on re-injection.
- [x] **Unit Test Verification**:
  - `61/61` xUnit tests pass (`202 ms`), covering `TextMacroMasker` (including `<item>` linking, chaining/reordering/dropped-token recovery), `OutboundContextBuffer` channel isolation, `GlossaryPromptBuilder` (anti-echo, casing/energy, framed user prompt), `TranslationHistoryBuffer`, `TranslationService` failover/no-op, and `NormalizeForFfxivFont` (Esperanto/Polish/Turkish/NFD/Japanese).
- [ ] **In-Game Verification** *(almost complete — verified in `tchetranslate-2026-12-21.log`)*:
  - [x] Verified live outbound translations (`9/9` OK, `869ms` connection test), macro-only instant pass-through (`01:50:17`), text macro masking (`macros=1` at `01:50:32` & `01:51:23`), slash command pass-through (`01:52:22`), and `AutoTranslatePayload` detection + instant pass-through (`01:54:24`, `sePayloads=1 (AutoTranslatePayload)`).
  - [ ] Optional final check: send a **mixed** message containing text + an Auto-Translate phrase or clickable linked item (confirming `payloads=1` after translation and link stays clickable).

---

## Phase 5: ImGui Settings UI & DtrBar Quick Toggle
**Goal**: Provide fast, clear in-game controls so players always know when outbound auto-translation is active.

- [x] Implement `ActiveChannelResolver` mapping `RaptureShellModule.ChatType` → `ChatChannel` so per-channel rules apply even when typing without a `/s` or `/p` prefix.
- [x] Implement `DtrBarController` (`IDtrBar`) showing live status (`TcheTL: OFF` / `TcheTL: EN` / `TcheTL: ...` while in-flight) with click-to-toggle and tooltip.
- [x] Guard against late in-flight sends if the user toggles auto-translation off mid-request.
- [x] Build 5-tab `ConfigWindow` using `Dalamud.Bindings.ImGui` and `WindowSystem`:
  - **General Tab**: Master toggle, DtrBar toggle, Source/Target languages, bypass prefix, local echo preview, error fallback policy.
  - **Channels Tab**: Per-channel outbound toggle & optional target language override table + bulk actions.
  - **Providers Tab**: Primary & optional Auto-Failover Fallback OpenAI-compatible LLM config, temperature, timeout, masked API keys, and **Test Translation**.
  - **Prompt & Glossary Tab**: Rolling context slider + Clear Context, custom system prompt editor, FFXIV glossary table with **Load FFXIV Presets**.
  - **History & Logs Tab**: Daily file logging controls + Open Log Folder, and live recent translations table (`TranslationHistoryBuffer`).
- [x] **In-Game Verification**:
  - Verified hot-reload disposal, `DtrBar` toggle, `ActiveChannelResolver` (`activeChatType=1 -> Say`), per-channel language override (`Say -> spanish (esperanto)`), `AllowedEntities.CJK` Japanese output, and Unicode/emoticon preservation (`onde comprou essa roupa chique? o.o -> kie aĉetis tiun elegantan vestaĵon? o.o`).

---

## Phase 5.5: Writing Modes, Style Presets & Quality-of-Life (Planned)
**Goal**: Go beyond translation by making `TcheTranslate` a flexible, player-controlled writing assistant for FFXIV chat.

- [x] **Prompt Casing & Energy Preservation** (anti-echo rule, elongated words/slang, ALL-CAPS vs. lowercase, exact emoticon preservation, and framed `<<<...>>>` user prompt).
- [x] **Removed Unused LRU Cache**: Dropped `MemoryLruCache` / `ITranslationCache` after outgoing logs showed `0` hits in `20` live messages, keeping the pipeline simple and always aligned with the active prompt, glossary, and model. Full macro/font normalization stays enabled inside **Test Translation**.
- [ ] **Grammar Fix Only ("Grammarly Mode")**: Switchable mode (`Translate` vs. `GrammarFix`) globally or per channel — fixes typos, spelling, and grammar in the same language while keeping tone and slang natural.
- [ ] **Custom Style Presets (Personas)**: User-created named presets injected into the system prompt (e.g., *Casual Gamer*, *Raid Callout*, *Polite / Formal JP*, *RP Persona*), assignable globally or per channel.
- [ ] **Quick Chat Subcommands**: `/tche on`, `/tche off`, `/tche toggle`, `/tche lang <target>`, `/tche mode translate|grammar`, `/tche style <name>`.
- [ ] **Trivial-Chat Instant Pass-Through**: Skip LLM calls (`0 ms`) for universal shorthand/emoticons (`o/`, `gg`, `tyfp`, `lol`, `???`, `rdy`).
- [ ] **Optional Auto-Split (>500 bytes)**: Split long translated messages cleanly across 2 chat lines instead of truncating.

---

## Phase 6: Hardening, CI & Packaging
**Goal**: Stabilize for daily raiding/gameplay and optional custom Dalamud repository distribution.

- [ ] Add GitHub Actions CI (`dotnet test` + plugin build verification).
- [ ] Stress-test rapid message bursts, provider timeouts, and auto-failover in-game.
- [ ] Write user setup guide (configuring Ollama or OpenAI/Groq API key, using `DtrBar` and `!raw`).
- [ ] Package release via `DalamudPackager`.
