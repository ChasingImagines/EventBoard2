using System;
using System.Collections.Generic;
using System.IO;
using Unity.Pipeline.Commands;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>
    /// Exposes <see cref="ChannelAutomation"/> to the Unity CLI and its MCP server.
    /// Compiled only when com.unity.pipeline is installed.
    /// </summary>
    internal static class EventBoardCommands
    {
        private const string Group = "eventboard";
        private const string ChannelHelp = "Channel as Group/Name, such as Player/Health";
        private const string ValueHelp = "JSON, such as 100, true, text or {\"x\":1,\"y\":2}. For GameObject and Transform an asset path";

        [CliGroupCommand(Group, "List event channels with type, current value, default, listeners and description.", Effect = CommandEffect.ReadOnly)]
        internal static ExitCode List(CommandContext cmd,
            [CliArg("search", "Only channels whose name or description contains this text")] string search = null) =>
            Run(cmd, () =>
            {
                foreach (ChannelAutomation.ChannelInfo channel in ChannelAutomation.List(search))
                    cmd.Result.WriteRecord(channel);
            });

        [CliGroupCommand(Group, "List the types a new channel can have.", Effect = CommandEffect.ReadOnly)]
        internal static ExitCode Types(CommandContext cmd) =>
            Run(cmd, () =>
            {
                foreach (string type in ChannelAutomation.Types())
                    cmd.Result.WriteRecord(new { type });
            });

        [CliGroupCommand(Group, "Create an event channel. Creates its group if needed.", Effect = CommandEffect.Additive)]
        internal static ExitCode Create(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("type", "signal for an event without a value, or a value type such as int. See eventboard types", Required = true)] string type,
            [CliArg("default", "Initial value. " + ValueHelp)] string defaultValue = null,
            [CliArg("saved", "Include the value in save files")] bool saved = false,
            [CliArg("description", "What the channel means and who raises it")] string description = null,
            [CliArg("folder", "Folder for the group asset, if the group has to be created")] string folder = ChannelAutomation.DefaultFolder) =>
            Run(cmd, () => cmd.Result.Write(ChannelAutomation.Create(channel, type, defaultValue, saved, description, folder)));

        [CliGroupCommand(Group, "Change the default, saved flag or description of a channel. Omitted settings stay unchanged.", Effect = CommandEffect.Idempotent)]
        internal static ExitCode Update(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("default", "Initial value. " + ValueHelp)] string defaultValue = null,
            [CliArg("saved", "Include the value in save files")] bool? saved = null,
            [CliArg("description", "What the channel means and who raises it")] string description = null) =>
            Run(cmd, () => cmd.Result.Write(ChannelAutomation.Update(channel, defaultValue, saved, description)));

        [CliGroupCommand(Group, "Rename a channel. References and save files keep working.", Effect = CommandEffect.Additive)]
        internal static ExitCode Rename(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("name", "New name, without the group", Required = true)] string name) =>
            Run(cmd, () => cmd.Result.Write(ChannelAutomation.Rename(channel, name)));

        [CliGroupCommand(Group, "Delete a channel. Requires confirm=true; use dry-run to see which files use it.", Effect = CommandEffect.Destructive)]
        internal static ExitCode Delete(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("confirm", "Delete the channel. Without it the call is refused")] bool confirm = false,
            [CliArg("dry-run", "Show which files use the channel without deleting it")] bool dryRun = false) =>
            Run(cmd, () =>
            {
                List<string> usedBy = ChannelAutomation.FindReferences(channel);
                if (!dryRun)
                {
                    if (!confirm)
                        throw new ArgumentException($"{usedBy.Count} file(s) use '{channel}'. Pass confirm=true to delete it, or dry-run=true to list them.");
                    ChannelAutomation.Delete(channel);
                }
                cmd.Result.Write(new { channel, deleted = !dryRun, usedBy });
            });

        [CliGroupCommand(Group, "Export channels as CSV, one per line. Edit it and pass it to eventboard import to change many channels at once.", Effect = CommandEffect.Destructive)]
        internal static ExitCode Export(CommandContext cmd,
            [CliArg("search", "Only channels whose name or description contains this text")] string search = null,
            [CliArg("output-path", "File to write, replacing it if it exists. Without it the CSV is returned")] string outputPath = null) =>
            Run(cmd, () =>
            {
                if (outputPath == null)
                {
                    cmd.Result.Write(new { csv = ChannelTable.Export(search) });
                    return;
                }
                ChannelTable.ExportFile(outputPath, search);
                cmd.Result.Write(new { path = outputPath });
            });

        [CliGroupCommand(Group, "Create, update and rename many channels from CSV. Columns: channel,type,default,saved,description,id. " +
            "Only channel is required, plus type for new channels. Missing columns stay unchanged, but an empty description or string default clears it. Channels not listed are kept. " +
            "Rows with an id are matched by it, so changing their name renames the channel. Nothing changes if any row is invalid.",
            Effect = CommandEffect.Idempotent)]
        internal static ExitCode Import(CommandContext cmd,
            [CliArg("csv", "CSV text. Give either csv or file")] string csv = null,
            [CliArg("file", "Path of a CSV file")] string file = null,
            [CliArg("dry-run", "Check the table and list the changes without applying them")] bool dryRun = false,
            [CliArg("folder", "Folder for groups that have to be created")] string folder = ChannelAutomation.DefaultFolder) =>
            Run(cmd, () =>
            {
                if ((csv == null) == (file == null))
                    throw new ArgumentException("Give either csv or file.");
                if (file != null && !File.Exists(file))
                    throw new ArgumentException($"No file at '{file}'.");

                foreach (ChannelTable.Change change in ChannelTable.Import(csv ?? File.ReadAllText(file), dryRun, folder))
                    cmd.Result.WriteRecord(change);
            });

        [CliGroupCommand(Group, "List who is connected to a channel in play mode, with object paths. Rows with listening=false hold the channel but have not subscribed, so check them when an event has no effect.", Effect = CommandEffect.ReadOnly)]
        internal static ExitCode Listeners(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel) =>
            Run(cmd, () =>
            {
                foreach (ChannelAutomation.ListenerSummary listener in ChannelAutomation.Listeners(channel))
                    cmd.Result.WriteRecord(listener);
            });

        [CliGroupCommand(Group, "Raise a channel in play mode, notifying its listeners.", Effect = CommandEffect.Additive)]
        internal static ExitCode Raise(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("value", "Leave out for signals. " + ValueHelp)] string value = null) =>
            Run(cmd, () => cmd.Result.Write(ChannelAutomation.Raise(channel, value)));

        [CliGroupCommand(Group, "Assign a channel to a component field in an open scene. Does not save the scene.", Effect = CommandEffect.Idempotent, Revertible = true)]
        internal static ExitCode Assign(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel,
            [CliArg("object", "GameObject name or hierarchy path, such as Canvas/HealthBar", Required = true)] string gameObject,
            [CliArg("component", "Component class name", Required = true)] string component,
            [CliArg("field", "Serialized field name", Required = true)] string field) =>
            Run(cmd, () =>
            {
                ChannelAutomation.Assign(gameObject, component, field, channel);
                cmd.Result.Write(new { channel, assignedTo = $"{gameObject}/{component}.{field}" });
            });

        [CliGroupCommand(Group, "List the saved scenes, prefabs and assets that use a channel.", Effect = CommandEffect.ReadOnly)]
        internal static ExitCode References(CommandContext cmd,
            [CliArg("channel", ChannelHelp, Required = true)] string channel) =>
            Run(cmd, () =>
            {
                foreach (string path in ChannelAutomation.FindReferences(channel))
                    cmd.Result.WriteRecord(new { path });
            });

        private static ExitCode Run(CommandContext cmd, Action action)
        {
            try
            {
                action();
                return ExitCode.Success;
            }
            catch (ArgumentException exception)
            {
                cmd.Log.Error(exception.Message);
                return ExitCode.InvalidUsage;
            }
        }
    }
}
