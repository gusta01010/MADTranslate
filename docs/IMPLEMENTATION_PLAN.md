# Implementation Plan — FFXIV Outgoing LLM Chat Translator

Each phase produces a testable milestone so core logic is verified before hooking into the live FFXIV client.

---

## Phase 0: Repository & Solution Scaffolding
**Goal**: Create a clean, buildable `.NET 10` solution with `Dalamud.NET.Sdk/15.0.0` and an xUnit test suite.

- [x] Add `.gitignore` and `nuget.config` (ignoring `bin/`, `obj/`, `.vs/`, `Dalamud.NET.Sdk/`).
- [x] Create `MADTranslate.sln` with:
  - `src/MADTranslate.Core/MADTranslate.Core.csproj` (`net10.0`)
  - `src/MADTranslate.Plugin/MADTranslate.Plugin.csproj` (`Dalamud.NET.Sdk/15.0.0`)
  - `tests/MADTranslate.Tests/MADTranslate.Tests.csproj` (`net10.0`, xUnit)
- [x] Create `MADTranslate.json` manifest.
- [x] Implement minimal `Plugin.cs`, `Configuration.cs`, and a `/mad` slash command opening the initial `ImGui` settings window.
- [x] **Verification**:
  - `dotnet test` passes (`1/1` passed).
  - `dotnet build` compiles `MADTranslate.dll` with `0 warnings, 0 errors` against Dalamud `15.x`.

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
  - Pass through all non-chat commands (`/ac`, `/macro`, `/echo`, `/gpose`, `/mad`, etc.) and empty-body channel switches (`/p`, `/fc`) untouched.
  - Handle instant bypass prefix both at the start (`!raw /p o/`) and after a channel command (`/p !raw o/`).
- [x] Implement `Utf8ChatSanitizer`:
  - Strip `\0` and control chars, collapse `\r`/`\n`/`\t` into single spaces.
  - Enforce FFXIV's 500-byte UTF-8 ceiling on valid Unicode `Rune` boundaries while accounting for command prefix byte length.
  - Add configurable `NormalizeForFfxivFont` (`Configuration.NormalizeForFfxivFont`, default `true`) to compose NFD accents (`e`+`́` → `é`), convert unsupported Latin Extended-A/B glyphs (`ĉ` → `c`, `ĵ` → `j`, `ł` → `l`, `ş` → `s`, smart quotes/dashes/ellipsis), and strip zero-width format chars (`U+200B`–`U+200F`, `U+2060`, `U+FEFF`), color emojis (`U+1F000–U+1FAFF`), variation selectors (`U+FE0E`/`U+FE0F`), and unassigned PUA codepoints (`U+E000–U+E01F`, `U+E0F0–U+F8FF`) so FFXIV's `AXIS` font never renders `=` missing-glyph boxes, while keeping Latin-1, Japanese/CJK, and active FFXIV icons (`U+E020–U+E0E9`) intact.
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
- [x] Implement dedicated daily file logging (`DailyFileLogger` in `Core/Logging`) writing to `%APPDATA%\XIVLauncher\pluginConfigs\MADTranslate\logs\madtranslate-YYYY-MM-DD.log` with retention cleanup, secret redaction (`Bearer`/`sk-...`), privacy-safe metadata-only default (`LogMessageContents = false`), UI controls, **Open Log Folder** button, and 7 unit tests.
- [x] **In-Game Verification**:
  - Loaded `src/MADTranslate.Plugin/bin/x64/Debug/MADTranslate.dll` in Dalamud `15.0.4.3`.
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
- [x] **In-Game Verification** *(verified in `madtranslate-2026-12-21.log`)*:
  - Verified live outbound translations (`869ms` connection test), macro-only instant pass-through (`<pos>`, `<item>`), text macro masking (`macros=1`), `AutoTranslatePayload` detection + instant pass-through (`sePayloads=1`), and `ChatLinkSnapshot` item capture (`itemId=8914`, `itemId=8916`).
  - Verified `Enhance` Portuguese language lock with English style presets active (`"Ah, saudações, meu bom amigo!"`, `"Ah, vejo que se encontra em Empyreum, meu caro."`) and `TrivialChatFilter` bypass in `Enhance` mode (`"hi"`).

---

## Phase 5: ImGui Settings UI & DtrBar Quick Toggle
**Goal**: Provide fast, clear in-game controls so players always know when outbound auto-translation is active.

- [x] Implement `ActiveChannelResolver` mapping `RaptureShellModule.ChatType` → `ChatChannel` so per-channel rules apply even when typing without a `/s` or `/p` prefix.
- [x] Implement `DtrBarController` (`IDtrBar`) showing live status (`MADTL: OFF` / `MADTL: EN` / `MADTL: ...` while in-flight) with click-to-toggle and tooltip.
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

## Phase 5.5: Writing Modes, Style Presets & Quality-of-Life
**Goal**: Go beyond translation by making `MADTranslate` a flexible, player-controlled writing assistant for FFXIV chat.

- [x] **Prompt Casing & Energy Preservation** (anti-echo rule, elongated words/slang, ALL-CAPS vs. lowercase, exact emoticon preservation, and framed `<<<...>>>` user prompt).
- [x] **Removed Unused LRU Cache**: Dropped `MemoryLruCache` / `ITranslationCache` after outgoing logs showed `0` hits in `20` live messages, keeping the pipeline simple and always aligned with the active prompt, glossary, and model. Full macro/font normalization stays enabled inside **Test Request**.
- [x] **Grammar Fix Only ("Grammarly Mode")**: Switchable `ProcessingMode` (`Translate` vs. `GrammarFix`) globally or per channel — hides unused language fields in UI, fixes transposed typos, missing accents, prepositions, punctuation, and scrambled word order in the same language (with few-shot prompt examples) while keeping casing/energy and macros intact.
- [x] **Custom Style Presets (Personas)**: User-created named `StylePreset` entries injected into the system prompt (with one-click **Load Default Presets**: *Casual Gamer*, *Raid Callout*, *Polite / Formal*, *Archaic RP*), assignable globally or per channel.
- [x] **Quick Chat Subcommands**: `MadCommandParser` supporting `/mad`, `on`, `off`, `toggle`, `lang <target>`, `mode translate|grammar`, `style <name|none>`, and `help`.
- [x] **Trivial-Chat Instant Pass-Through**: `TrivialChatFilter` skips LLM calls (`0 ms`) for universal shorthand (`o/`, `gg`, `tyfp`, `lol`, `ok`, `brb`, `rdy`), laughter (`kkkkk`, `hahaha`), emoticons (`:d`, `o.o`, `>.<`, `^^`), numbers, and punctuation.
- [x] **Optional Auto-Split (>500 bytes)**: `Utf8ChatSanitizer.SplitForChat` splits long plain-text messages across multiple chat lines on word boundaries (with Unicode `Rune` fallback), preserving command prefixes on every chunk.
- [x] **Unit Test Verification**: `112/112` xUnit tests pass (`425 ms`), including `TrivialChatFilterTests`, `MadCommandParserTests`, `GrammarFix`/style prompt tests, mode-isolated `OutboundContextBuffer`, `SplitForChat`, and `OpenAiCompatibleProvider` wire verification.

---

## Phase 5.6: Conversational Context & Enhance Mode
**Goal**: Give the LLM real same-channel conversational awareness (`0–20` messages) and cleanly separate *pure grammar fixes* from *style rewriting*.

- [x] **Read-Only Same-Channel Chat Context (`0–20` messages)**:
  - [x] Added `ChatContextListener` in `Plugin/Game/` subscribing read-only to Dalamud 15 `IChatGui.ChatMessage(IHandleableChatMessage)` (`OriginalSender` / `OriginalMessage` via `ExtractText()`, zero inbound translation, zero chat printing, zero disk logging).
  - [x] Replaced `OutboundContextBuffer` with `ChannelChatContextBuffer` (`maxPerChannel = 20`) keeping strict per-`ChatChannel` isolation (`Say`, `Party`, `FreeCompany`, `Alliance`, `Shout`, `Yell`, `Tell`, `Linkshell1–8`, `CWLS1–8`, `NoviceNetwork`; `/r` reads `Tell` context) plus live `Buffered:` counter in **Prompt & Styles**.
  - [x] Expanded **Prompt & Styles** context slider to **`0–20`** (skipping listener buffering when `0`).
- [x] **Clean 3-Mode `ProcessingMode` Separation** *(intentionally skipped a bloated 4th `Expand` mode — players can use `Enhance` + a custom Style Preset instead)*:
  - [x] **`Translate`**: Change language (+ optional Style Preset + same-channel context).
  - [x] **`GrammarFix`**: Pure typo, accent, preposition & word-order fix in the same language (**ignores** Style Presets and chat history so it stays strictly faithful).
  - [x] **`Enhance`**: Same-language rewrite/polish using the active **Style Preset** + same-channel context (never invents facts), with explicit input-language lock + multilingual PT/EN few-shot examples so English style presets never force English output.
  - [x] Extended `MadCommandParser` (`/mad mode translate|grammar|enhance`), `DtrBarController` (`MADTL: ENH`), and **General** / **Channels** / **Prompt & Styles** / **History & Logs** UI tabs.
- [x] **Unit Test Verification**: `117/117` xUnit tests pass (`229 ms`), covering `ChannelChatContextBuffer` (`0–20` cap, per-channel isolation, `GetSummary`), `GrammarFix` ignoring Style Presets, `Enhance` language-lock & applying Style Presets/context, and `/mad mode enhance`.
- [x] **Optional `max_tokens` & `reasoning_effort` Controls**: Added `MaxTokens` (`0` = omit / provider default, `16–4096`), `ReasoningEffortMode` (`Default`, `None`, `Minimal`, `Low`), `finish_reason == "length"` truncation detection (`TranslationResult.Truncated` + actionable empty-output error), and HTTP 400 reasoning hint in `OpenAiCompatibleProvider` + **Providers** tab.
- [x] **Export / Import Presets & Full Config**: Added `ConfigTransferCodec` (`madtranslate.presets` & `madtranslate.config` v1 envelopes, plus backward-compatible import of legacy `tchetranslate.*` exports, raw array/single preset/raw `MADTranslate.json` support, bounds clamping, format/version guards, API keys stripped by default on export and preserved when omitted/blank on import) with clipboard + preview/confirmation modals in **General** and **Prompt & Styles**.
- [x] **Emoticon Masking & Prompt Refinements**: Added deterministic standalone emoticon/kaomoji masking in `TextMacroMasker` (with lambda restore safety for `$` tokens and strict URL/time/ratio boundaries), anti-repetition rules preventing `Enhance`/context from repeating prior greetings, and `GrammarFix` preservation of expressive elongations (`142/142` tests passing in `555 ms`).
- [x] **In-Game Verification** *(verified in `madtranslate-2026-12-21.log`)*:
  - Verified `Enhance` with custom `Wide-Eyed Sprout` & `Gentleman Inspector` personas, Portuguese language lock, live `ctx=1` / `ctx=2` same-channel context, `MaxTokens=513` + `Reasoning=Minimal` (`895ms–1658ms` on `google/gemini-3.5-flash-lite`), and `Custom Prompt Instructions` UI header fix.

---

## Phase 5.7: Preview Before Send
**Goal**: Let players optionally review, edit, cancel, or regenerate outbound drafts with a short steering hint before anything hits FFXIV chat (OFF by default to keep zero-friction instant chat intact).

- [x] Add optional `RegenerationHint` to `TranslationRequest`, `GlossaryPromptBuilder.BuildUserPrompt`, and `OpenAiCompatibleProvider`.
- [x] Add `PreviewBeforeSend` (`false` by default) to `Configuration`, `ConfigTransferCodec`, and **General** tab.
- [x] Extract `PendingOutboundDraft`, shared `SendDraft`, and `RegenerateDraft` in `OutboundChatHook` so immediate-send and preview-send share the exact same encoding, link-snapshot restore, history, and logging path.
- [x] Add compact floating `PreviewWindow` (queue counter, original text, editable draft + live UTF-8 byte count, **Send**, **Cancel**, **Regenerate** + one-line steering hint input, truncation/error display).
- [x] Add unit tests for `RegenerationHint` prompt framing and `PreviewBeforeSend` config transfer round-trip (`144/144` tests passing).
- [x] In-game verification of Preview Before Send (editing, cancelling, regenerating with a steering hint, and queued messages).
- [x] **Enhance Language Lock, Zero-Priming Prompt Overhaul & Speaker Gender** *(driven by live history screenshots)*:
  - Eliminated Pink Elephant lexical priming by stripping all hardcoded language names and foreign sample words from `Enhance`, `GrammarFix`, `Translate`, and `SpeakerGender` prompts, switching to concise positive framing, `<input>...</input>` + `<context>...</context>` separation with anti-repetition variety & preset-language override rules, conditional `⟦n⟧` placeholder injection (omitted when the message has no macros/links/emoticons so models never hallucinate `⟦0⟧`), and a post-input recency anchor (`149/149` tests passing).
  - Exposed **Language (Auto or lock)** (`SourceLanguage`) in **General** for `Enhance` and `GrammarFix`, echoing any non-`Auto` lock into both the system prompt and the post-input recency anchor to prevent small models from drifting into another language.
  - Added `PreserveEmoticonsInEnhance` (`true` by default) toggle in **General** so `Enhance` personas can optionally adapt or drop emoticons (while macros/links and `Translate`/`GrammarFix` emoticons always remain masked verbatim; `150/150` tests passing).
  - Prevented `Enhance` from answering/replying to questions by instructing both the system prompt and post-input recency anchor to rephrase `<input>` as the player's own outgoing chat message so questions stay questions and statements stay statements.
  - Prevented `Enhance` personas from erasing words into pure silence/punctuation (e.g., `hi` → `...`).
  - Added optional `PlayerGender` (`Unspecified` default, `Male`, `Female`, `Neutral`) with purely language-agnostic grammatical-agreement guidance.
- [x] **Unified Tagged Context Buffer & General Tab Declutter**:
  - Replaced per-channel buffers inside `ChannelChatContextBuffer` with a single unified in-memory ring buffer (`maxMessages = 80`, slider `0–80`) tagging every line by source channel (`[say]`, `[party]`, `[ls1]`, `[cwls1]`, `[fc]`, etc.) and marking our character's own lines `(you)` via `IObjectTable.LocalPlayer` / `TellOutgoing`.
  - Passed `current outgoing channel: [<tag>]` into the `<context>` system message in `OpenAiCompatibleProvider`, and isolated private `/tell` entries so they only appear when sending in `Tell`/`Reply`.
  - Decluttered the **General** tab with compact 2-column top toggles, collapsed **Chat Behavior** and **Backup & Sharing** sections, and moved `PreserveEmoticonsInEnhance` into **Prompt & Styles**.
- [x] **Non-Conversational Text-Transformation Prompt Overhaul** *(preventing models from answering `"how are you?"`)*:
  - Reframed all 3 modes in `GlossaryPromptBuilder` as a **non-conversational text-transformation utility** (replacing chatbot/persona wording with `target writing style / linguistic register`), explicitly treating `<source_text>` as inert player draft text (*never answer questions, reply to greetings, or continue the conversation*) while preserving speech acts (*questions remain questions, greetings remain greetings*) and zero hardcoded language priming.
  - Consolidated `OpenAiCompatibleProvider` to a strict **1 `system` + 1 `user`** message layout ordered **task-first → read-only `<chat_context>` (with `(channel: [<tag>])` & `(you)` markers) → `<source_text>` → `<output>...</output>` anchor**, added pragmatic-equivalence guidance for casual `Translate`, and implemented `<output>...</output>` extraction (stripping any stray preamble/commentary, with graceful plain-text fallback).

---

## Phase 6: Hardening, CI & Packaging
**Goal**: Stabilize for daily raiding/gameplay and optional custom Dalamud repository distribution.

- [ ] Add GitHub Actions CI (`dotnet test` + plugin build verification).
- [ ] Stress-test rapid message bursts, provider timeouts, and auto-failover in-game.
- [ ] Write user setup guide (configuring Ollama or OpenAI/Groq API key, using `DtrBar` and `!raw`).
- [ ] Package release via `DalamudPackager`.
