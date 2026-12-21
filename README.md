# TcheTranslate — FFXIV Outgoing LLM Chat Translator (Dalamud Plugin)

An automatic, **outgoing-only (Player → World)** real-time chat translator for **Final Fantasy XIV**, built with the **Dalamud SDK** (`Dalamud.NET.Sdk` `15.0.0`, `.NET 10.0-windows`, `C# 14`) and inspired by **EchoXIV**.

## How It Works
1. Type naturally in your native language in the standard FFXIV chat box.
2. The plugin intercepts your message at `ShellCommandModule.ExecuteCommandInner` / `UIModule.ProcessChatBoxEntry` before it reaches the server (skipping macros automatically).
3. It masks FFXIV commands/tokens/links, translates the message asynchronously via your configured **LLM** (OpenAI-compatible API or local **Ollama**, with optional auto-failover), normalizes unsupported FFXIV bitmap-font glyphs, and automatically sends the translated message into chat.

## Key Features
- **Zero-Friction Outbound Flow**: Intercepts outgoing chat via `ShellCommandModule.ExecuteCommandInner` & `UIModule.ProcessChatBoxEntry` directly from the native FFXIV chat box (skipping macros automatically via `RaptureShellModule.MacroCurrentLine`).
- **LLM-First + Auto-Failover**: Supports any OpenAI-compatible `/chat/completions` endpoint (OpenAI, NanoGPT, Groq, OpenRouter, DeepSeek, LM Studio, Ollama `/v1`), with primary → fallback failover and rolling per-channel context. Every message is translated live so prompt, glossary, and style changes apply immediately.
- **Language-Agnostic & Per-Channel Rules**: Configurable source and target languages globally or per chat channel (e.g., Party in `English`, FC in `Portuguese`, Shout in `Japanese`), resolved even when typing without a `/s` or `/p` prefix.
- **FFXIV-Aware**: Preserves slash commands (`/p`, `/fc`, `/t Name@World`), passes through non-chat commands (`/ac`, `/macro`, `/echo`), masks text macros (`<t>`, `<pos>`, `<se.1>`, `<recast.*>`) and binary `SeString` clickable links (Items, Maps, Auto-Translate), preserves CJK characters (`AllowedEntities.CJK`), normalizes unsupported `AXIS` font glyphs (`ĉ → c`, `ĵ → j`, smart quotes), matches user casing/energy with anti-echo prompt framing, and includes a live `DtrBar` toggle (`TcheTL: EN / OFF / ...`) + `!raw` instant bypass + custom FFXIV glossary.
- **Dedicated Daily Logs & History**: Live 5-tab ImGui UI (`/tche`) with translation history & latency tracking, plus secret-redacted daily logs at `%APPDATA%\XIVLauncher\pluginConfigs\TcheTranslate\logs\tchetranslate-YYYY-MM-DD.log`.

## Documentation
- **[System Architecture](docs/ARCHITECTURE.md)** — Outgoing-only LLM architecture, Dalamud SDK & EchoXIV reference analysis, `ProcessChatBoxEntry` hook & re-injection flow, `SeString` masking, and safety rules.
- **[Project Structure](docs/PROJECT_STRUCTURE.md)** — Solution layout (`Core` vs. `Plugin` vs. `Tests`), directory tree, Dalamud SDK notes, and coding conventions.
- **[Implementation Plan](docs/IMPLEMENTATION_PLAN.md)** — Phased development roadmap (Phases 0–6, including Phase 5.5 Grammarly Mode & Custom Style Presets) with checklists and verification criteria.

## Tech Stack
- **SDK**: `Dalamud.NET.Sdk` `15.0.0`
- **Runtime / Language**: `.NET 10.0-windows` (`x64`), `C# 14`
- **UI**: `Dalamud.Bindings.ImGui` + `Dalamud.Interface.Windowing`
- **Game Interop**: `FFXIVClientStructs` + `IGameInteropProvider`
