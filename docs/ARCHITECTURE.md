# System Architecture — FFXIV Outgoing LLM Chat Translator (Dalamud Plugin)

## 1. Overview & Design Goals

This plugin provides **automatic, outgoing-only (Player → World), real-time chat translation** inside Final Fantasy XIV using the **Dalamud SDK** (`Dalamud.NET.Sdk` `15.0.0`, `.NET 10.0-windows`, `C# 14`) and **LLM providers** (OpenAI / OpenAI-compatible APIs, local Ollama, etc.).

### Core Objective
> The player types naturally in their native language in the standard FFXIV chat box → the plugin intercepts the submission before it reaches the server → translates it asynchronously via an LLM → automatically sends the translated message into the game chat.

### Design Goals
1. **Outgoing-Only Focus (Player → World)**: Zero incoming chat hooking, zero chat-log clutter, zero overlay windows required. All engineering effort focuses on fast, reliable outbound interception and natural FFXIV-aware LLM translation.
2. **Zero Frame Drops**: All LLM HTTP calls run strictly off the main game thread (`Task.Run` / `HttpClient`). Native game calls (`UIModule.ProcessChatBoxEntry`, `ShellCommandModule.ExecuteCommandInner`, `IChatGui.PrintError`) are marshaled back onto the main thread via `IFramework.RunOnFrameworkThread`.
3. **Protocol & Payload Integrity**: Preserve FFXIV slash commands (`/p`, `/fc`, `/t Name@World`, `/s`, `/sh`, `/a`, `/l1`–`/l8`, `/cwl1`–`/cwl8`), text macros (`<t>`, `<pos>`, `<flag>`, `<se.1>`), and `SeString` payloads (Auto-Translate, Item links, Map links) so the LLM never corrupts in-game tokens.
4. **LLM-First Translation with Failover**: Support OpenAI / OpenAI-compatible endpoints (OpenAI, Groq, OpenRouter, DeepSeek, LM Studio) and local **Ollama**, with optional primary → fallback provider failover (inspired by EchoXIV).
5. **Language-Agnostic**: Any configurable `Source -> Target` language pair globally or per chat channel.

---

## 2. Reference Analysis: Dalamud SDK & EchoXIV

### 2.1 Dalamud.NET.Sdk (`15.0.0`) Findings
Inspecting `Dalamud.NET.Sdk/Sdk/Sdk.props` and `Sdk.targets` reveals the exact build environment:
- **Runtime & Language**: `net10.0-windows`, `LangVersion 14.0`, `PlatformTarget x64`, `Nullable=enable`, `AllowUnsafeBlocks=true`.
- **Provided Assemblies (`Private="false"`)**:
  - `Dalamud` & `Dalamud.Common`
  - `Dalamud.Bindings.ImGui` (modern ImGui bindings, replacing legacy `ImGuiNET`)
  - `FFXIVClientStructs` & `InteropGenerator.Runtime`
  - `Lumina` & `Dalamud.Excel.Sheets`
  - `Newtonsoft.Json`, `Serilog`, `Microsoft.Extensions.ObjectPool`
- **Packaging**: `DalamudPackager` `15.0.0` is automatically included to generate the plugin manifest and distributable `.zip`.
- **Assembly Resolution**: Resolves Dalamud libraries from `%APPDATA%\XIVLauncher\addon\Hooks\dev\` (overridable via `DALAMUD_HOME`), verified by the `EnsureDalamudLibPathExists` MSBuild target.

### 2.2 EchoXIV Reference Takeaways
Analyzing **EchoXIV** (`ssalazar217` / `SteSE`, a Dalamud chat translation plugin) highlights key patterns to adopt — and where our outgoing-only design simplifies them:
- **Adopt — Zero-Friction Chat Box UX**: Players type directly in FFXIV's native chat box rather than a separate ImGui text input.
- **Adopt — Provider Abstraction & Auto-Failover**: A clean provider interface with automatic fallback (e.g., cloud LLM → local Ollama) prevents chat interruptions during API rate limits or outages.
- **Adopt — Local AI Support**: First-class support for local LLM endpoints (Ollama) for zero-cost, private, low-latency translation.
- **Simplify — Outgoing-Only Pipeline**: Unlike EchoXIV's bidirectional flow + overlay UI, we omit `IChatGui.ChatMessage` inbound hooks, overlay rendering, and self-echo deduplication, keeping the plugin lightweight, predictable, and easy to maintain.

### 2.3 FFXIVClientStructs Interop (`ExecuteCommandInner` & `ProcessChatBoxEntry`)
- Rather than hardcoding fragile assembly signatures that break every FFXIV patch, we leverage `FFXIVClientStructs`'s `ShellCommandModule.MemberFunctionPointers.ExecuteCommandInner` and `UIModule.MemberFunctionPointers.ProcessChatBoxEntry` together with Dalamud's `IGameInteropProvider.HookFromAddress<T>(...)`.
- In-game macros are skipped cleanly by checking `RaptureShellModule.Instance()->MacroCurrentLine >= 0` (`-1` when idle).
- When re-injecting the translated message, we construct a native `FFXIVClientStructs.FFXIV.Client.System.String.Utf8String` via `Utf8String.FromSequence(encodedBytes)`, call `SanitizeString(SafeChatEntities, null)` (including both `AllowedEntities.Payloads` `0x40` and `AllowedEntities.CJK` `0x400` so links and Japanese/Korean/Chinese text survive intact), invoke the matching `Original` function on the Framework thread inside a scoped re-entrancy guard (`_isSendingTranslated`), and free native memory via `Dtor(true)`.

---

## 3. High-Level Architecture

```mermaid
flowchart TB
    subgraph FFXIV["FFXIV Game Process (Main Thread)"]
        ChatBox["Chat Input Box\n(UIModule.ProcessChatBoxEntry)"]
        DtrBar["Server Info Bar\n(IDtrBar Quick Toggle)"]
        ImGuiUI["ImGui Settings Window\n(Dalamud.Bindings.ImGui)"]
        EchoErr["Local Feedback\n(IChatGui.PrintError / Echo)"]
    end

    subgraph Interception["Outbound Interception & Re-Injection Layer"]
        OutHook["OutboundChatHook\n(IGameInteropProvider)"]
        Reentrancy["Re-entrancy Guard\n(Framework-Thread Flag)"]
        Sanitizer["Native Utf8String Builder\n& SanitizeString"]
    end

    subgraph Pipeline["Core Translation Pipeline (Pure C#, Off-Thread)"]
        CmdParser["Slash Command &\nChannel Classifier"]
        Tokenizer["SeString & Game-Token\nMasker / Restorer"]
        Context["Optional Rolling\nOutbound Context"]
        Router["TranslationService\n(Failover & Timeout)"]
    end

    subgraph Providers["LLM Providers (ILlmTranslationProvider)"]
        OpenAI["OpenAI / Compatible\n(GPT-4o-mini, Groq, OpenRouter)"]
        Ollama["Local Ollama\n(localhost:11434)"]
    end

    ChatBox -->|"1. User presses Enter"| OutHook
    OutHook -->|"Bypass if re-injected"| Reentrancy
    OutHook -->|"2. Suppress raw send & enqueue"| CmdParser
    CmdParser --> Tokenizer
    Tokenizer --> Context
    Context --> Router
    Router -->|"Primary"| OpenAI
    Router -.->|"Auto-Failover"| Ollama
    Router -->|"3. Translated text"| Tokenizer
    Tokenizer -->|"4. RunOnFrameworkThread"| Sanitizer
    Sanitizer --> Reentrancy
    Reentrancy -->|"5. Original ProcessChatBoxEntry"| ChatBox
    Router -.->|"On Error (NotifyOnly)"| EchoErr

    ImGuiUI -.->|"Config"| Router
    DtrBar -.->|"Instant ON/OFF"| OutHook
```

---

## 4. Outbound Sequence Flow (Player → World)

```mermaid
sequenceDiagram
    actor Player
    participant Game as UIModule.ProcessChatBoxEntry
    participant Hook as OutboundChatHook
    participant Pipe as TranslationPipeline (Async)
    participant LLM as Primary / Fallback LLM
    participant FW as IFramework (Main Thread)

    Player->>Game: Types "/p puxa tudo <se.1>" and presses Enter
    Game->>Hook: Detour triggered with Utf8String*
    Hook->>Hook: Check Re-entrancy Guard (false)
    Hook->>Hook: Parse command -> Channel=Party, Prefix="/p ", Body="puxa tudo <se.1>"
    alt Non-chat command (/ac, /macro, /echo) OR bypass prefix (!raw) OR channel disabled
        Hook->>Game: Call Original(utf8String) immediately
    else Outbound translation enabled for channel
        Hook-->>Game: Return early (suppress original raw send)
        Hook->>Pipe: Dispatch async job (prefix="/p ", body="puxa tudo <se.1>")
        Pipe->>Pipe: Mask tokens -> "puxa tudo ⟦0⟧"
        Pipe->>LLM: Translate(PT -> EN) with FFXIV system prompt
        LLM-->>Pipe: "pull everything ⟦0⟧"
        Pipe->>Pipe: Restore tokens -> "/p pull everything <se.1>"
        Pipe->>Pipe: Validate <= 500 UTF-8 bytes & strip newlines
        Pipe->>FW: RunOnFrameworkThread(() => Re-inject)
        FW->>Hook: _isSendingTranslated = true (try/finally)
        FW->>Game: Call Original(translatedUtf8String)
        Game-->>Player: Sends "/p pull everything <se.1>" to FFXIV server
    end
```

---

## 5. Module Breakdown

### 5.1 Outbound Interception (`Plugin/Game/OutboundChatHook.cs`)
- Hooks `UIModule.ProcessChatBoxEntry` via `IGameInteropProvider.HookFromAddress`.
- Reads the incoming `Utf8String*` into managed text + `SeString` payload representation.
- **Re-entrancy Guard**: A main-thread boolean (`_isSendingTranslated`) wrapped in `try/finally` ensures re-injected messages pass straight through to `Original(...)`.
- **Active Channel Detection**: When the player types without a slash prefix (e.g., `oi pessoal`), resolves whether outbound translation applies based on the active chat channel or global default setting.
- **Failure Policy (Configurable)**:
  - `NotifyOnly` (Recommended default): Prints an error locally via `IChatGui.PrintError` and **does not** leak the untranslated message to public chat.
  - `SendOriginal`: Falls back to sending the original untranslated text if all providers fail or time out.
- **Instant Bypass Prefix**: Typing a configurable prefix (default `!` or `!raw `, e.g. `!raw o/`) strips the prefix and sends immediately without calling the LLM.

### 5.2 Slash Command & Channel Classifier (`Core/Parsing`)
- **Translatable Outbound Prefixes**:
  - `/s`, `/say`, `/p`, `/party`, `/a`, `/alliance`, `/fc`, `/freecompany`
  - `/sh`, `/shout`, `/y`, `/yell`, `/n`, `/novice`
  - `/t <Name@World>`, `/tell <Name@World>`, `/r`, `/reply`
  - `/l1`–`/l8`, `/linkshell1`–`/linkshell8`, `/cwl1`–`/cwl8`, `/cwlinkshell1`–`/cwlinkshell8`
  - `/em`, `/emote` (optional toggle, off by default)
- **Always Pass-Through (Never Intercepted)**:
  - Any other slash command (`/ac`, `/action`, `/macro`, `/micon`, `/echo`, `/gpose`, `/waymark`, `/countdown`, `/xlplugins`, plugin commands, etc.).
- **UTF-8 & Font-Safe Sanitizer**: Strips `\r`, `\n`, `\0`, enforces FFXIV's 500-byte UTF-8 ceiling on valid UTF-8 rune boundaries, and optionally normalizes characters missing from FFXIV's default `AXIS` bitmap font (Latin Extended-A/B such as Esperanto `ĉ`/`ĵ`, Polish `ł`, Turkish `ş`/`ğ`/`ı`, decomposed combining marks, and typographic smart quotes/dashes) while preserving Latin-1 (`ç`, `ã`, `é`, `ñ`, `ü`) and Japanese/CJK intact.

### 5.3 `SeString` & Game-Token Masker (`Core/Tokens` & `Plugin/Game/SeStringMasker`)
- Protects both text macros (`<t>`, `<pos>`, `<flag>`, `<mo>`, `<1>`–`<8>`, `<se.1>`–`<se.16>`) and binary `SeString` payloads (`AutoTranslatePayload`, `ItemPayload`, `MapLinkPayload`, `PlayerPayload`, `QuestPayload`).
- Replaces each token with `⟦0⟧`, `⟦1⟧`, etc., instructs the LLM system prompt to preserve `⟦n⟧` verbatim, and restores them after translation (safely appending any payload if an LLM unexpectedly drops a marker).

### 5.4 LLM Translation Providers (`Core/Providers`)
Unified interface focused on fast, natural chat translation:

```csharp
public interface ILlmTranslationProvider
{
    string Id { get; }
    string DisplayName { get; }

    Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        CancellationToken cancellationToken);
}
```

| Provider | Endpoint | Best For |
| :--- | :--- | :--- |
| **OpenAI-Compatible** | Configurable Base URL + `/v1/chat/completions` | Low-latency cloud LLMs (`gpt-4o-mini`, Groq Llama/Qwen, OpenRouter, DeepSeek) |
| **Ollama (Local)** | `http://localhost:11434/api/chat` | Free, private, offline local models (`qwen2.5:7b`, `gemma3:4b`, `llama3.2`) |

- **Auto-Failover Chain**: Primary provider → optional Fallback provider on timeout, HTTP 429, or 5xx error.
- **FFXIV-Aware System Prompt & Framed User Turn**: Concise, deterministic (`temperature: 0.1–0.2`), explicitly instructs the LLM to translate informal/slang/elongated chat into the target language without echoing the source, match capitalization and energy (ALL-CAPS vs. casual lowercase, emoticons), output **only** the translated chat message (delimiters/quotes stripped), keep `⟦n⟧` placeholders untouched, and apply user-defined FFXIV glossary terms (e.g., `TB`, `PF`, `LB3`, `MT/OT`). The user message is framed with `Translate the following FFXIV chat message into {Target} ... <<<{text}>>>` to prevent fast/distilled models from echoing bare inputs.

### 5.5 Rolling Context (`Core/Context`)
- **No Response Cache**: Outgoing chat translation is intentionally uncached (live LLM call every message) so every message reflects the latest prompt, glossary, model, and conversational context — avoiding stale outputs. Repeated shorthand (`o/`, `gg`, `tyfp`, `lol`, `ok`) is planned to be handled by zero-latency trivial-chat pass-through (Phase 5.5).
- **Optional Rolling Outbound Context**: Keeps the last `N` (e.g., 3–5) translated messages per channel so follow-up messages keep consistent phrasing and pronouns.

### 5.6 Observability & File Logging (`Core/Logging/DailyFileLogger.cs`)
- **Dedicated Daily Log Files**: In addition to Dalamud's shared `dalamud.log` (`IPluginLog`), `TcheTranslate` writes structured, timestamped diagnostics to:
  ```text
  %APPDATA%\XIVLauncher\pluginConfigs\TcheTranslate\logs\tchetranslate-YYYY-MM-DD.log
  ```
- **Format**: `[yyyy-MM-dd HH:mm:ss.fff zzz] [LEVEL] [Category] Message` (single-line sanitized to prevent log injection).
- **Privacy-Safe Default**: `LogMessageContents` defaults to `false` (logs channel, provider, latency, UTF-8 byte counts, macro/payload counts, and errors only). Players can opt in to logging raw/translated message text from `/tche`.
- **Rotation & Retention**: Rolls daily by local date and automatically deletes expired `tchetranslate-*.log` files older than `LogRetentionDays` (default `7`, configurable `1–30`).
- **Secret Redaction**: Automatically masks `Bearer <token>` headers and `sk-...` / `sk-proj-...` key patterns before writing to disk.

### 5.7 UI & Quick Controls (`Plugin/UI`)
- **Server Info Bar (`IDtrBar`) Badge**: Compact always-visible status (`TL: OFF` / `TL: PT→EN`) — left-click toggles outbound translation on/off immediately so the player always knows whether auto-translate is active; right-click opens Settings.
- **ImGui Settings Window (`Dalamud.Bindings.ImGui` + `WindowSystem`)**:
  - **General Tab**: Master toggle, default Source/Target languages, bypass prefix (`!raw`), failure policy (`NotifyOnly` / `SendOriginal`), local preview echo option.
  - **Channels Tab**: Per-channel outbound enable/disable + optional per-channel target language override (e.g., FC in PT-BR, Party in EN).
  - **LLM Providers Tab**: Primary & Fallback provider selection, Base URL, API key (password-masked), model name, timeout, and a **"Test Connection"** button.
  - **Prompt & Glossary Tab**: Custom FFXIV glossary entries, editable system prompt, temperature/context settings.
  - **History & Logs Tab**: Daily file logging controls, Open Log Folder, and recent outbound translations (`Original -> Translated`, latency, provider/errors).

---

## 6. Threading, Safety & Dalamud Constraints

1. **Main-Thread Rule**: Never call `UIModule.ProcessChatBoxEntry` or `IChatGui` off the main thread. Always marshal via `IFramework.RunOnFrameworkThread`.
2. **No Blocking in Hooks**: Never call `.Result` or `.Wait()` inside `ProcessChatBoxEntry` — returning early and dispatching async work guarantees zero frame hitching.
3. **Clean Disposal**: Dispose `Hook<T>`, `IDtrBarEntry`, `ICommandManager` commands, `HttpClient`, and `CancellationTokenSource` in `Plugin.Dispose()` for safe hot-reloading in Dalamud DevTools.
4. **Secret Safety**: Store API keys locally in Dalamud plugin config, mask them in ImGui (`ImGuiInputTextFlags.Password`), and never log keys or auth headers via `IPluginLog`.
