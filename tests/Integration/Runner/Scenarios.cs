using System;
using System.Collections.Generic;
using System.Linq;

internal sealed record Scenario(string Name, bool Restore = false, bool Graphics = false,
    bool Patcher = true, bool Keep = false, bool Proton = false, bool ReleasePackages = false)
{
    internal bool ApiOnly => Name is "api-only" or "blocked";
    internal bool Campaign => Name.StartsWith("campaign", StringComparison.Ordinal);
    internal bool Reload => Name is "campaign-progress" or "campaign-maps" or "campaign-story" or "campaign-records"
        or "campaign-cooperation" or "campaign-workshop";
    internal string Label => Name + (ReleasePackages ? " (release ZIPs)" : "") +
        (Restore ? " + supplier reinstall" : "") + (Patcher ? "" : " (without patcher)");

    private static readonly string[] Features =
    {
        "generated", "board", "travel", "trade", "workshop", "progression", "maps", "boarding", "takeover",
        "story", "records", "screens", "views", "assets", "drops", "abilities", "orders", "allocations", "cooperation"
    };
    private static readonly string[] Systems = { "cannon", "soder", "overload", "collector", "decontaminate", "power" };

    internal static IEnumerable<string> Suite()
    {
        yield return "--api-only";
        yield return "--api-only --no-patcher";
        yield return "--blocked";
        yield return "--blocked --no-patcher";
        yield return "--profiles";
        yield return "";
        yield return "--campaign-only --restore-campaign";
        foreach (var feature in Features)
            yield return "--campaign-only --" + feature;
        foreach (var system in Systems)
            yield return "--campaign-only --systems --" + system;
        yield return "--examples";
    }

    internal static Scenario[] Parse(string[] args)
    {
        var options = new HashSet<string>(args, StringComparer.Ordinal);
        if (options.Count != args.Length) throw new ArgumentException("Duplicate option.");
        bool keep = options.Remove("--keep");
        bool graphics = options.Remove("--graphics");
        bool proton = options.Remove("--proton");
        Scenario ParseOne(HashSet<string> flags)
        {
            bool patcher = !flags.Remove("--no-patcher");
            bool release = false;
            bool restore = flags.Remove("--restore-campaign");
            string name;
            if (flags.Remove("--api-only")) name = "api-only";
            else if (flags.Remove("--blocked")) name = "blocked";
            else if (patcher && flags.Remove("--profiles")) name = "profiles";
            else if (flags.Remove("--tutorial-only")) name = "tutorial-only";
            else if (flags.Remove("--examples")) name = "campaign-examples";
            else if (patcher && flags.Remove("--packages")) name = "campaign-packages";
            else if (patcher && flags.Remove("--release-packages"))
            {
                release = true;
                name = "campaign-packages";
            }
            else if (flags.Remove("--campaign-only"))
            {
                if (flags.Remove("--systems"))
                {
                    var system = Systems.FirstOrDefault(key => flags.Remove("--" + key)) ?? "cannon";
                    name = "campaign-systems-" + system;
                }
                else
                {
                    var feature = Features.FirstOrDefault(key => flags.Remove("--" + key));
                    name = feature switch
                    {
                        null => "campaign",
                        "progression" => "campaign-progress",
                        _ => "campaign-" + feature
                    };
                }
            }
            else name = "tutorial";

            if (flags.Count != 0 || (restore && name is not ("campaign" or "campaign-generated" or "campaign-board")))
                throw new ArgumentException("Unknown or incompatible options. Use --list for valid scenarios.");
            return new Scenario(name, restore, graphics || name is "campaign-assets" or "campaign-views",
                patcher, keep, proton, release);
        }

        if (!options.Remove("--suite")) return new[] { ParseOne(options) };
        if (options.Count != 0) throw new ArgumentException("--suite accepts --keep, --graphics and --proton only.");
        return Suite().Select(line => ParseOne(new HashSet<string>(
            line.Split(' ', StringSplitOptions.RemoveEmptyEntries), StringComparer.Ordinal))).ToArray();
    }
}
