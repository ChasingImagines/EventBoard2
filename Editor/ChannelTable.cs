using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>
    /// Reads and writes channels as CSV, one per line, for editing many at once.
    /// </summary>
    /// <remarks>
    /// Columns are channel, type, default, saved, description and id, in any order. Rows with an id are matched
    /// by it, so changing their name renames the channel. Channels missing from the table are never deleted.
    /// </remarks>
    public static class ChannelTable
    {
        [Serializable]
        public sealed class Change
        {
            /// <summary>"create", "update" or "rename".</summary>
            public string action;
            public string channel;
            /// <summary>Previous name for a rename, otherwise null.</summary>
            public string from;
        }

        private sealed class Row
        {
            public int Line;
            public ChannelBase Existing;
            public Type Type;
            public string Group;
            public string Name;
            public string Default;
            public bool? Saved;
            public string Description;

            public string FullName => $"{Group}/{Name}";
            public bool IsRenamed => Existing != null && Existing.name != Name;
        }

        private const int ShortIdLength = 8;
        private static readonly string[] s_columns = { "channel", "type", "default", "saved", "description", "id" };

        public static string Export(string search = null)
        {
            var csv = new StringBuilder(string.Join(",", s_columns)).Append('\n');
            var ids = new HashSet<string>(AllChannels()
                .Where(channel => channel.Id.Length > ShortIdLength)
                .GroupBy(channel => channel.Id.Substring(0, ShortIdLength))
                .Where(group => group.Count() == 1)
                .Select(group => group.First().Id));

            foreach (ChannelBase channel in AllChannels())
            {
                ChannelAutomation.ChannelInfo info = ChannelAutomation.Describe(channel);
                if (!string.IsNullOrEmpty(search)
                    && info.channel.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0
                    && info.description.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                bool isAmbiguous = ChannelAssets.Groups.Count(group => group.name == ChannelAssets.GroupOf(channel).name) > 1;
                string[] cells =
                {
                    isAmbiguous ? $"{info.asset}/{channel.name}" : info.channel,
                    info.type,
                    DefaultCell(channel, info.defaultValue),
                    info.saved ? "true" : "false",
                    info.description,
                    ids.Contains(channel.Id) ? channel.Id.Substring(0, ShortIdLength) : channel.Id
                };
                csv.Append(string.Join(",", cells.Select(Escape))).Append('\n');
            }
            return csv.ToString();
        }

        /// <summary>Writes the table with a byte order mark, which Excel needs to recognize UTF-8.</summary>
        public static void ExportFile(string path, string search = null) =>
            File.WriteAllText(path, Export(search), new UTF8Encoding(true));

        /// <summary>Applies a table. Nothing changes if any row is invalid; the exception then lists every problem.</summary>
        /// <param name="csv">The table. Commas, semicolons and tabs are recognized as separators.</param>
        /// <param name="dryRun">Only check the table and return the changes it would make.</param>
        /// <param name="folder">Where to save groups that have to be created.</param>
        /// <returns>The rows that differ from the project.</returns>
        public static List<Change> Import(string csv, bool dryRun = false, string folder = ChannelAutomation.DefaultFolder)
        {
            List<Row> rows = ReadRows(csv, folder).Where(HasChanges).ToList();
            List<Change> changes = rows.Select(row => new Change
            {
                action = row.Existing == null ? "create" : row.IsRenamed ? "rename" : "update",
                channel = row.FullName,
                from = row.IsRenamed ? ChannelAssets.DisplayName(row.Existing) : null
            }).ToList();

            if (!dryRun && rows.Count > 0)
                ChannelAssets.Batch(() => Apply(rows, folder));
            return changes;
        }

        private static void Apply(List<Row> rows, string folder)
        {
            // Two steps, so that channels can swap names.
            List<Row> renamed = rows.Where(row => row.IsRenamed).ToList();
            foreach (Row row in renamed)
                ChannelAssets.RenameChannel(row.Existing, Guid.NewGuid().ToString("N"));
            foreach (Row row in renamed)
                ChannelAssets.RenameChannel(row.Existing, row.Name);

            foreach (Row row in rows)
            {
                if (row.Existing != null)
                    ChannelAutomation.Apply(row.Existing, row.Default, row.Saved, row.Description);
                else
                    ChannelAutomation.Create(row.FullName, row.Type.Name, row.Default, row.Saved ?? false, row.Description, folder);
            }
        }

        private static bool HasChanges(Row row)
        {
            if (row.Existing == null || row.IsRenamed)
                return true;
            if (row.Saved.HasValue && row.Saved != row.Existing.IsSaved)
                return true;
            if (row.Description != null && row.Description != row.Existing.Description)
                return true;
            if (row.Default == null)
                return false;

            string current = ChannelAutomation.Describe(row.Existing).defaultValue;
            Type valueType = row.Existing.ValueType;
            return typeof(UnityEngine.Object).IsAssignableFrom(valueType)
                ? row.Default != current
                : ChannelAutomation.NormalizeJson(row.Default, valueType) != current;
        }

        private static List<Row> ReadRows(string csv, string folder)
        {
            List<(int line, List<string> cells)> records = Parse(csv ?? string.Empty);
            if (records.Count == 0)
                throw new ArgumentException($"The table is empty. Expected the header {string.Join(",", s_columns)}.");

            List<string> header = records[0].cells.Select(cell => cell.Trim().ToLowerInvariant()).ToList();
            string unknown = header.FirstOrDefault(column => !s_columns.Contains(column));
            if (unknown != null || !header.Contains("channel") || header.Distinct().Count() != header.Count)
                throw new ArgumentException($"The first line must name the columns, using {string.Join(", ", s_columns)}. 'channel' is required.");

            List<ChannelBase> channels = AllChannels().ToList();
            var rows = new List<Row>();
            var errors = new List<string>();
            foreach ((int line, List<string> cells) in records.Skip(1))
            {
                try
                {
                    if (cells.Count != header.Count)
                        throw new ArgumentException($"Expected {header.Count} cells but found {cells.Count}. Put cells that contain separators in quotes.");

                    string Cell(string column)
                    {
                        int index = header.IndexOf(column);
                        return index < 0 ? null : cells[index];
                    }
                    rows.Add(ReadRow(line, Cell, channels, folder));
                }
                catch (ArgumentException exception)
                {
                    errors.Add($"Line {line}: {exception.Message}");
                }
            }

            FindConflicts(rows, channels, errors);
            if (errors.Count > 0)
                throw new ArgumentException($"Nothing was changed.\n{string.Join("\n", errors)}");
            return rows;
        }

        private static Row ReadRow(int line, Func<string, string> cell, List<ChannelBase> channels, string folder)
        {
            (string groupName, string name) = ChannelAutomation.SplitName(cell("channel").Trim());
            var row = new Row { Line = line, Group = groupName, Name = name, Description = cell("description") };
            ChannelGroup group = ChannelAutomation.FindGroup(groupName);

            string id = cell("id")?.Trim();
            if (!string.IsNullOrEmpty(id))
            {
                List<ChannelBase> matches = id.Length < ShortIdLength
                    ? new List<ChannelBase>()
                    : channels.Where(channel => channel.Id.StartsWith(id, StringComparison.Ordinal)).ToList();
                if (matches.Count != 1)
                    throw new ArgumentException($"No channel has the id '{id}'. Leave the id empty for new channels.");

                row.Existing = matches[0];
                if (ChannelAssets.GroupOf(row.Existing) != group)
                    throw new ArgumentException($"'{ChannelAssets.DisplayName(row.Existing)}' cannot move to another group, because references to it would break.");
            }
            else if (group != null)
            {
                row.Existing = group.channels.FirstOrDefault(channel => channel != null && channel.name == name);
            }
            else
            {
                ChannelAutomation.CheckNewGroup(groupName, folder);
            }

            string type = cell("type")?.Trim();
            if (!string.IsNullOrEmpty(type))
                row.Type = ChannelAutomation.FindType(type);
            else if (row.Existing == null)
                throw new ArgumentException($"'{row.FullName}' is new and needs a type.");

            if (row.Existing != null)
            {
                Type actual = row.Existing.GetType();
                if (row.Type != null && row.Type != actual)
                    throw new ArgumentException($"'{row.FullName}' is of type {ChannelTypes.Label(actual)}, which cannot be changed. Delete it and create a new channel.");
                row.Type = actual;
            }

            row.Saved = ReadSaved(cell("saved"));
            row.Default = cell("default");
            // An empty cell is a real value only for text.
            if (row.Default != null && row.Default.Trim().Length == 0 && ChannelTypes.ValueTypeOf(row.Type) != typeof(string))
                row.Default = null;
            ChannelAutomation.CheckSettings(row.Type, row.Default, row.Saved == true);
            return row;
        }

        private static bool? ReadSaved(string cell)
        {
            // Spreadsheets write booleans in capitals.
            switch (cell?.Trim().ToLowerInvariant())
            {
                case null:
                case "":
                    return null;
                case "true":
                    return true;
                case "false":
                    return false;
                default:
                    throw new ArgumentException($"'{cell}' is not a valid saved value. Use true or false.");
            }
        }

        private static void FindConflicts(List<Row> rows, List<ChannelBase> channels, List<string> errors)
        {
            foreach (IGrouping<ChannelBase, Row> same in rows.Where(row => row.Existing != null).GroupBy(row => row.Existing))
            {
                foreach (Row row in same.Skip(1))
                    errors.Add($"Line {row.Line}: '{ChannelAssets.DisplayName(row.Existing)}' is already listed on line {same.First().Line}.");
            }

            var listed = new HashSet<ChannelBase>(rows.Select(row => row.Existing).Where(channel => channel != null));
            var names = new HashSet<(object group, string name)>(channels
                .Where(channel => !listed.Contains(channel))
                .Select(channel => ((object)ChannelAssets.GroupOf(channel), channel.name)));

            foreach (Row row in rows)
            {
                object group = (object)ChannelAutomation.FindGroup(row.Group) ?? row.Group;
                if (!names.Add((group, row.Name)))
                    errors.Add($"Line {row.Line}: '{row.FullName}' is used by more than one channel.");
            }
        }

        private static IEnumerable<ChannelBase> AllChannels() => ChannelAssets.Groups.SelectMany(ChannelAssets.ChannelsOf);

        /// <summary>Text is written without JSON quotes unless reading it back would then give something else.</summary>
        private static string DefaultCell(ChannelBase channel, string json)
        {
            if (json == null || channel.ValueType != typeof(string))
                return json ?? string.Empty;

            string text = ((Channel<string>)channel).DefaultValue ?? string.Empty;
            return ChannelAutomation.NormalizeJson(text, typeof(string)) == json ? text : json;
        }

        private static string Escape(string cell) =>
            cell.IndexOfAny(new[] { ',', ';', '\t', '"', '\n', '\r' }) < 0 ? cell : $"\"{cell.Replace("\"", "\"\"")}\"";

        /// <summary>Splits CSV into records with the line each one starts on. Quoted cells may contain line breaks.</summary>
        internal static List<(int line, List<string> cells)> Parse(string csv)
        {
            csv = csv.TrimStart('\uFEFF');
            int headerEnd = csv.IndexOfAny(new[] { '\r', '\n' });
            string header = headerEnd < 0 ? csv : csv.Substring(0, headerEnd);
            char separator = new[] { ',', ';', '\t' }.OrderByDescending(candidate => header.Count(c => c == candidate)).First();

            var records = new List<(int, List<string>)>();
            var cells = new List<string>();
            var cell = new StringBuilder();
            bool quoted = false;
            int line = 1;
            int startLine = 1;

            void EndRecord()
            {
                cells.Add(cell.ToString());
                cell.Clear();
                if (cells.Any(value => value.Trim().Length > 0))
                    records.Add((startLine, cells));
                cells = new List<string>();
            }

            for (int i = 0; i < csv.Length; i++)
            {
                char current = csv[i];
                if (current == '\n')
                    line++;

                if (quoted)
                {
                    if (current != '"')
                        cell.Append(current);
                    else if (i + 1 < csv.Length && csv[i + 1] == '"')
                        cell.Append(csv[i++]);
                    else
                        quoted = false;
                }
                else if (current == '"' && cell.Length == 0)
                {
                    quoted = true;
                }
                else if (current == separator)
                {
                    cells.Add(cell.ToString());
                    cell.Clear();
                }
                else if (current == '\n')
                {
                    EndRecord();
                    startLine = line;
                }
                else if (current != '\r')
                {
                    cell.Append(current);
                }
            }

            if (quoted)
                throw new ArgumentException($"Line {startLine}: a quoted cell is not closed.");
            EndRecord();
            return records;
        }
    }
}
