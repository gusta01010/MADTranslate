# Project Structure & Solution Layout

## 1. Design Philosophy: Core vs. Game Separation

To keep the codebase clean and **unit-testable via `dotnet test` without launching FFXIV**, the solution separates pure C# logic from Dalamud/`FFXIVClientStructs` interop:

1. **`MADTranslate.Core`** (`net10.0` class library):
   - Zero references to `Dalamud` or `FFXIVClientStructs`.
   - Contains outbound slash-command parsing, UTF-8 sanitization, text macro masking, LLM providers (OpenAI-compatible & Ollama), failover routing, glossary, and rolling outbound context.
2. **`MADTranslate.Plugin`** (`Dalamud.NET.Sdk/15.0.0`, `net10.0-windows`, `x64`):
   - References `MADTranslate.Core`.
   - Contains only the Dalamud entry point, `UIModule.ProcessChatBoxEntry` hook, `SeString` payload bridge, `IDtrBar` toggle, and `ImGui` settings UI.
3. **`MADTranslate.Tests`** (`net10.0`, xUnit):
   - Unit tests for `MADTranslate.Core` (command parsing, 500-byte UTF-8 truncation & splitting, token masking, provider JSON payloads, failover, trivial-chat filtering, and prompt/context isolation).

---

## 2. Directory Layout

```text
ffxiv-translation-project/
├── README.md
├── MADTranslate.sln
├── .gitignore
├── docs/
│   ├── ARCHITECTURE.md               # Outgoing-only LLM architecture & reference analysis
│   ├── PROJECT_STRUCTURE.md          # This file (solution layout & conventions)
│   └── IMPLEMENTATION_PLAN.md        # Phased roadmap & acceptance criteria
│
├── src/
│   ├── MADTranslate.Core/
│   │   ├── MADTranslate.Core.csproj
│   │   ├── Models/
│   │   │   ├── ChatChannel.cs                 # Supported outbound chat channels
│   │   │   ├── TranslationModels.cs           # ProcessingMode, PlayerGender, TranslationRequest & Result
│   │   │   └── ChannelAndHistoryModels.cs     # ChannelRule, StylePreset, GlossaryEntry, HistoryBuffer
│   │   ├── Parsing/
│   │   │   ├── OutboundCommandParser.cs       # Parses /p, /fc, /t Name@World, bypass prefix
│   │   │   ├── MadCommandParser.cs           # Parses /mad quick subcommands
│   │   │   ├── TrivialChatFilter.cs           # Instant 0 ms skip for shorthand/laughter/emoticons
│   │   │   └── Utf8ChatSanitizer.cs           # Font normalization, 500B ceiling & SplitForChat
│   │   ├── Tokens/
│   │   │   └── TextMacroMasker.cs             # Protects <t>, <pos>, <flag>, <se.1>, <recast.*> & emoticons
│   │   ├── Logging/
│   │   │   └── DailyFileLogger.cs             # Thread-safe daily rolling log + retention & redaction
│   │   ├── Context/
│   │   │   ├── ChannelChatContextBuffer.cs    # Read-only unified tagged context buffer (0-80 msgs)
│   │   │   └── GlossaryPromptBuilder.cs       # Builds prompts for Translate, GrammarFix & Enhance
│   │   ├── Providers/
│   │   │   ├── ILlmTranslationProvider.cs
│   │   │   ├── OpenAiCompatibleOptions.cs     # Endpoint options & ReasoningEffortMode
│   │   │   └── OpenAiCompatibleProvider.cs    # OpenAI, Groq, OpenRouter, DeepSeek, Ollama /v1
│   │   ├── Serialization/
│   │   │   └── ConfigTransferCodec.cs         # Versioned JSON export/import for presets & config
│   │   └── Services/
│   │       └── TranslationService.cs          # Primary LLM -> Auto-Failover -> Result
│   │
│   └── MADTranslate.Plugin/
│       ├── MADTranslate.Plugin.csproj        # <Project Sdk="Dalamud.NET.Sdk/15.0.0">
│       ├── MADTranslate.json                 # Dalamud plugin manifest
│       ├── Plugin.cs                          # IDalamudPlugin entry point & DI wiring
│       ├── Configuration.cs                   # IPluginConfiguration persisted by Dalamud
│       ├── Services/
│       │   └── PluginServices.cs              # Dalamud [PluginService] container
│       ├── Game/
│       │   ├── OutboundChatHook.cs            # Hooks ExecuteCommandInner & ProcessChatBoxEntry
│       │   ├── ActiveChannelResolver.cs       # Maps RaptureShellModule.ChatType -> ChatChannel
│       │   ├── ChatLinkSnapshot.cs            # Captures/restores AgentChatLog link state (<item>, etc.)
│       │   ├── ChatContextListener.cs         # Read-only IChatGui.ChatMessage unified context listener
│       │   └── SeStringMasker.cs              # Preserves clickable links & Auto-Translate payloads
│       └── UI/
│           ├── DtrBarController.cs            # Server Info Bar quick toggle [MADTL: EN / OFF / ...]
│           ├── PreviewWindow.cs               # Compact optional Preview Before Send review bar
│           └── ConfigWindow.cs                # 5-tab ImGui settings & history window
│
└── tests/
    └── MADTranslate.Tests/
        ├── MADTranslate.Tests.csproj
        ├── TranslationModelsTests.cs
        ├── Context/
        │   ├── ChannelChatContextBufferTests.cs
        │   └── GlossaryPromptBuilderTests.cs
        ├── Logging/
        │   └── DailyFileLoggerTests.cs
        ├── Models/
        │   └── TranslationHistoryBufferTests.cs
        ├── Parsing/
        │   ├── OutboundCommandParserTests.cs
        │   ├── MadCommandParserTests.cs
        │   ├── TrivialChatFilterTests.cs
        │   └── Utf8ChatSanitizerTests.cs
        ├── Providers/
        │   └── OpenAiCompatibleProviderTests.cs
        ├── Serialization/
        │   └── ConfigTransferCodecTests.cs
        ├── Services/
        │   └── TranslationServiceTests.cs
        └── Tokens/
            └── TextMacroMaskerTests.cs
```

---

## 3. Notes on `Dalamud.NET.Sdk`

- **SDK Reference**: `MADTranslate.Plugin.csproj` uses `<Project Sdk="Dalamud.NET.Sdk/15.0.0">`, resolved automatically from NuGet. It sets `net10.0-windows`, `LangVersion 14.0`, `x64`, and automatically references `Dalamud`, `Dalamud.Bindings.ImGui`, `FFXIVClientStructs`, `Lumina`, `Newtonsoft.Json`, `Serilog`, and `DalamudPackager`.
- **Local `Dalamud.NET.Sdk/` Folder**: Currently present in the workspace as a reference clone. It is not required for builds once NuGet SDK resolution is used (should be ignored in `.gitignore` or removed when initializing the root repo).
- **Dalamud Libraries Path**: Resolved from `%APPDATA%\XIVLauncher\addon\Hooks\dev\` by default (overridable via `DALAMUD_HOME`).

---

## 4. Coding Conventions

- **Nullable Reference Types**: Enabled (`<Nullable>enable</Nullable>`) across all projects.
- **Async Suffix**: All async methods end in `Async` and accept a `CancellationToken`.
- **Unsafe Code**: Confined strictly to `MADTranslate.Plugin/Game/OutboundChatHook.cs`, `ActiveChannelResolver.cs`, and `ChatLinkSnapshot.cs`. `MADTranslate.Core` stays 100% safe managed C#.
- **Secret Hygiene**: Never log API keys or Authorization headers via `IPluginLog` or `DailyFileLogger` (which also redacts `Bearer` / `sk-...` patterns defensively).
