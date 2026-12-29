namespace AgentHarness.Chat.Models;

/// <summary>Matches reasoning controls to model families with known request formats.</summary>
public static class ReasoningLevels
{
    /// <summary>Lists supported stops in increasing order.</summary>
    public static string[] For(ChatModelOptions options)
    {
        string model = options.Model.Split(':')[0].ToLowerInvariant();

        string[] levels = options.Provider switch
        {
            "ollama" when model.StartsWith("gpt-oss") => ["low", "medium", "high"],
            "ollama" when model is "qwen3" or "qwen3.5" or "deepseek-r1" => ["off", "on"],
            "openai" => OpenAi(model),
            "compatible" when model.StartsWith("gpt-oss") => ["low", "medium", "high"],
            "compatible" when options.Think => ["off", "on"],
            _ => ["automatic"]
        };

        return levels;
    }

    private static string[] OpenAi(string model)
    {
        string[] levels = model switch
        {
            "gpt-5.4" or "gpt-5.5" or "gpt-5.2" => ["none", "low", "medium", "high", "xhigh"],
            "gpt-5.1" => ["none", "low", "medium", "high"],
            "gpt-5.3-codex" or "gpt-5.2-codex" => ["low", "medium", "high", "xhigh"],
            "gpt-5" or "gpt-5-mini" or "gpt-5-nano" => ["minimal", "low", "medium", "high"],
            "o3" or "o3-mini" or "o4-mini" => ["low", "medium", "high"],
            "o1" or "gpt-5-codex" => ["low", "medium", "high"],
            _ => ["automatic"]
        };

        return levels;
    }

    internal static string Select(ChatModelOptions options)
    {
        string[] levels = For(options);

        if (options.Effort != null && levels.Contains(options.Effort))
        {
            return options.Effort;
        }

        if (levels.Length == 1)
        {
            return "automatic";
        }

        if (levels[0] == "off")
        {
            string toggle = options.Think ? "on" : "off";

            return toggle;
        }

        if (!options.Think && levels.Contains("none"))
        {
            return "none";
        }

        return "medium";
    }
}
