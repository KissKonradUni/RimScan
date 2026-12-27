using System;
using System.Collections.Generic;
using System.IO;

namespace RimScan.Cli;

/// <summary>What was typed after the command.</summary>
internal sealed class Options
{
    public List<string> Paths { get; } = new();
    public string Rules { get; private set; } = Path.Combine(AppContext.BaseDirectory, "rules.json");
    public string? Json { get; private set; }
    public Tier MinTier { get; private set; } = Tier.Suspicious;

    /// <exception cref="ArgumentException">Says what is wrong.</exception>
    public static Options Parse(IReadOnlyList<string> words)
    {
        var options = new Options();
        for (int i = 0; i < words.Count; i++)
        {
            string Value() => ++i < words.Count ? words[i] : throw new ArgumentException($"{words[i - 1]} needs a value");
            switch (words[i])
            {
                case "--rules":
                    options.Rules = Value();
                    break;
                case "--json":
                    options.Json = Value();
                    break;
                case "--min-tier":
                    string tier = Value();
                    options.MinTier = Enum.TryParse(tier, ignoreCase: true, out Tier known) && Enum.IsDefined(known)
                        ? known : throw new ArgumentException($"There is no tier {tier}");
                    break;
                case var word when word.StartsWith("--", StringComparison.Ordinal):
                    throw new ArgumentException($"There is no option {word}");
                default:
                    options.Paths.Add(words[i]);
                    break;
            }
        }
        return options.Paths.Count > 0 ? options : throw new ArgumentException("Which path?");
    }
}
