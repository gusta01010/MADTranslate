# MADTranslate — FFXIV Outgoing LLM Chat Translator (Dalamud Plugin)

An automatic, **outgoing-only (Player → World)** real-time chat translator for **Final Fantasy XIV**, built with the **Dalamud SDK** (`Dalamud.NET.Sdk` `15.0.0`, `.NET 10.0-windows`, `C# 14`) and inspired by **EchoXIV**.

## How It Works
1. Type naturally in your native language in the standard FFXIV chat box.
2. The plugin intercepts your message at `ShellCommandModule.ExecuteCommandInner` / `UIModule.ProcessChatBoxEntry` before it reaches the server (skipping macros automatically).
3. It masks FFXIV commands/tokens/links, translates the message asynchronously via your configured **LLM** (OpenAI-compatible API or local **Ollama**, with optional auto-failover), normalizes unsupported FFXIV bitmap-font glyphs, and automatically sends the translated message into chat.

## Key Features
- **Zero-Friction Outbound Flow**: Intercepts outgoing chat via `ShellCommandModule.ExecuteCommandInner` & `UIModule.ProcessChatBoxEntry` directly from the native FFXIV chat box (skipping macros automatically via `RaptureShellModule.MacroCurrentLine`).
- **LLM-First + Auto-Failover**: Supports any OpenAI-compatible `/chat/completions` endpoint (OpenAI, NanoGPT, Groq, OpenRouter, DeepSeek, LM Studio, Ollama `/v1`), with primary → fallback failover, optional `max_tokens` & `reasoning_effort` controls (`Default`, `None`, `Minimal`, `Low`) with truncation detection, and a unified channel-tagged rolling context buffer. Every message is translated live so prompt, glossary, and style changes apply immediately.
- **Language-Agnostic & Per-Channel Rules**: Configurable source/target languages, processing mode (`Translate`, `GrammarFix`, or `Enhance`), and style preset globally or per chat channel (e.g., Party in `English`, FC in `GrammarFix`, Say in `Enhance` + `Archaic RP`), resolved even when typing without a `/s` or `/p` prefix.
- **Writing Modes, Style Presets & Context**: Built-in **Grammar Fix Only** (faithful same-language fix, preserves expressive elongations, ignores Style Presets), **Enhance / Style** (non-conversational text-transformation rewrite with inert `<source_text>` boundaries, `<output>` tag extraction, balanced bidirectional language lock, anti-reply protection so questions/greetings are never answered, anti-repetition context rules, anti-silence protection, and toggleable emoticon preservation via `PreserveEmoticonsInEnhance`), optional **Language (Auto or lock)** for `Enhance` and `GrammarFix`, optional **Speaker Gender** (`Unspecified`, `Male`, `Female`, `Neutral`) for accurate gendered grammar agreement, **user-created Custom Style Presets** (*Casual Gamer*, *Raid Callout*, *Polite / Formal*, *Archaic RP*, or your own), optional **Preview Before Send** (OFF by default — compact floating bar to review, edit, cancel, or regenerate with a steering hint), **clipboard Export / Import** for presets and full config (API keys stripped by default), **read-only unified channel-tagged chat context (`0–80` msgs)** strictly in memory (`[say]`, `[party]`, `[ls1]`, `(you)`, active-channel indicator, `/tell` kept private to Tell/Reply), **trivial-chat instant skip** (`0 ms`), **optional auto-split** (>500 bytes), and quick `/mad` subcommands (`on`, `off`, `toggle`, `lang`, `mode`, `style`, `help`).
- **FFXIV-Aware**: Preserves slash commands (`/p`, `/fc`, `/t Name@World`), passes through non-chat commands (`/ac`, `/macro`, `/echo`), masks text macros (`<t>`, `<pos>`, `<item>`, `<se.1>`, `<recast.*>`), standalone emoticons/kaomoji (`:>`, `:D`, `:3`, `o/`, `>.<`, `$_$`), and binary `SeString` payloads (Auto-Translate, Item/Map links), captures/restores transient `AgentChatLog` link state (`ChatLinkSnapshot`), preserves CJK characters (`AllowedEntities.CJK`), normalizes unsupported `AXIS` font glyphs (`ĉ → c`, `ĵ → j`, smart quotes), matches user casing/energy with anti-echo prompt framing, and includes a live `DtrBar` toggle (`MADTL: EN / GRAM / ENH / OFF / ...`) + `!raw` instant bypass + custom FFXIV glossary.
- **Dedicated Daily Logs & History**: Live 5-tab ImGui UI (`/mad`) with translation history & latency tracking, plus secret-redacted daily logs at `%APPDATA%\XIVLauncher\pluginConfigs\MADTranslate\logs\madtranslate-YYYY-MM-DD.log`.

## Documentation
- **[System Architecture](docs/ARCHITECTURE.md)** — Outgoing-only LLM architecture, Dalamud SDK & EchoXIV reference analysis, `ProcessChatBoxEntry` hook & re-injection flow, `SeString` masking, and safety rules.
- **[Project Structure](docs/PROJECT_STRUCTURE.md)** — Solution layout (`Core` vs. `Plugin` vs. `Tests`), directory tree, Dalamud SDK notes, and coding conventions.
- **[Implementation Plan](docs/IMPLEMENTATION_PLAN.md)** — Phased development roadmap (Phases 0–6, including Phase 5.5 Writing Modes, Phase 5.6 Same-Channel Context `0–20` + Enhance Mode, and Phase 5.7 Preview Before Send) with checklists and verification criteria.

## Tech Stack
- **SDK**: `Dalamud.NET.Sdk` `15.0.0`
- **Runtime / Language**: `.NET 10.0-windows` (`x64`), `C# 14`
- **UI**: `Dalamud.Bindings.ImGui` + `Dalamud.Interface.Windowing`
- **Game Interop**: `FFXIVClientStructs` + `IGameInteropProvider`

...also thank you for the great name idea, Ashe!
