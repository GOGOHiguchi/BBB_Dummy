using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace LaFinca.Vehicles.Editor
{
    /// <summary>
    /// Writes the field census as a Markdown table: one section per type, one row per serialized field, plus the tier
    /// totals and the hub's default view. The committed census document is this output.
    /// </summary>
    internal static class FieldCensusDocument
    {
        public static string Generate(string title, string preamble)
        {
            var builder = new StringBuilder();
            builder.Append("# ").AppendLine(title).AppendLine();
            if (!string.IsNullOrEmpty(preamble)) builder.AppendLine(preamble.TrimEnd()).AppendLine();

            var censuses = FieldCensus.All
                .OrderBy(census => AssemblyOrder(census.Type.Assembly.GetName().Name))
                .ThenBy(census => census.Type.Assembly.GetName().Name, StringComparer.Ordinal)
                .ThenBy(census => census.Title, StringComparer.Ordinal)
                .ToList();

            builder.AppendLine("## Totals by tier").AppendLine();
            var tiers = (FieldTier[])Enum.GetValues(typeof(FieldTier));
            builder.Append("| Assembly | Types | Fields | ").Append(string.Join(" | ", tiers.Select(tier => tier.ToString()))).AppendLine(" |");
            builder.Append("|---|---:|---:|").Append(string.Concat(tiers.Select(_ => "---:|"))).AppendLine();
            foreach (var group in censuses.GroupBy(census => census.Type.Assembly.GetName().Name))
            {
                var entries = group.SelectMany(census => census.Entries).ToList();
                builder.Append($"| {group.Key} | {group.Count()} | {entries.Count} | ")
                    .Append(string.Join(" | ", tiers.Select(tier => entries.Count(entry => entry.Tier == tier))))
                    .AppendLine(" |");
            }

            var all = censuses.SelectMany(census => census.Entries).ToList();
            builder.Append($"| **All** | {censuses.Count} | {all.Count} | ")
                .Append(string.Join(" | ", tiers.Select(tier => all.Count(entry => entry.Tier == tier))))
                .AppendLine(" |").AppendLine();

            builder.AppendLine("## Midgard Drive Vehicle hub: default view").AppendLine();
            builder.AppendLine("Fields shown without expanding any group. Each axle counts once, whatever its number of wheels.").AppendLine();
            foreach (var profileOn in new[] { false, true })
            {
                var slots = VehicleHubLayout.DefaultSlots(profileOn).ToList();
                builder.AppendLine($"Axle profiles {(profileOn ? "on" : "off")}: {slots.Count} fields.").AppendLine();
                builder.AppendLine("| Section | Object | Field |").AppendLine("|---|---|---|");
                foreach (var slot in slots)
                {
                    var label = FieldCensus.For(VehicleHubLayout.OwnerType(slot.Owner)).Get(slot.Path).Label;
                    builder.AppendLine($"| {slot.Section} | {slot.Owner} | {Escape(label)} (`{slot.Path}`) |");
                }

                builder.AppendLine();
            }

            builder.AppendLine("## Fields by type").AppendLine();
            foreach (var census in censuses)
            {
                builder.AppendLine($"### {census.Title} (`{census.Type.FullName}`, {census.Type.Assembly.GetName().Name})").AppendLine();
                builder.AppendLine("| Field | Tier | Section | Label | Tooltip |").AppendLine("|---|---|---|---|---|");
                foreach (var entry in census.Entries)
                {
                    var condition = entry.VisibleWhen != null ? " (conditional)" : string.Empty;
                    builder.AppendLine($"| `{entry.Path}` | {entry.Tier}{condition} | {Escape(entry.Section)} | {Escape(entry.Label)} | {Escape(entry.Tooltip)} |");
                }

                builder.AppendLine();
            }

            return builder.ToString().Replace("\r\n", "\n");
        }

        private static int AssemblyOrder(string assembly) =>
            assembly == "LaFinca.Vehicles" ? 0
            : assembly.StartsWith("LaFinca.Vehicles.CombatKit", StringComparison.Ordinal) ? 2
            : 1;

        private static string Escape(string text) => (text ?? string.Empty).Replace("|", "\\|").Replace("\n", " ");
    }
}
