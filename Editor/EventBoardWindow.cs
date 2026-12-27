using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Yasin.EventBoard2.Editor
{
    /// <summary>Project-wide overview: live values in play mode, and where channels are used.</summary>
    internal sealed class EventBoardWindow : EditorWindow
    {
        private readonly List<ChannelBase> _visible = new List<ChannelBase>();
        private string _search = string.Empty;

        private VisualElement _monitor;
        private VisualElement _references;
        private MultiColumnListView _table;
        private ScrollView _details;
        private ScrollView _report;

        [MenuItem("Tools/EventBoard 2")]
        public static void Open()
        {
            var window = GetWindow<EventBoardWindow>("EventBoard 2");
            window.minSize = new Vector2(480f, 400f);
        }

        private void OnEnable()
        {
            ChannelAssets.Changed += RefreshChannels;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        private void OnDisable()
        {
            ChannelAssets.Changed -= RefreshChannels;
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        }

        private void CreateGUI()
        {
            _monitor = CreateMonitor();
            _references = CreateReferences();

            rootVisualElement.Add(CreateToolbar());
            rootVisualElement.Add(_monitor);
            rootVisualElement.Add(_references);
            ShowTab(_monitor);

            RefreshChannels();
            rootVisualElement.schedule.Execute(() =>
            {
                if (Application.isPlaying)
                    _table.RefreshItems();
            }).Every(200);
        }

        private Toolbar CreateToolbar()
        {
            var toolbar = new Toolbar();
            var monitorTab = new ToolbarToggle { text = "Monitor", value = true };
            var referencesTab = new ToolbarToggle { text = "References" };

            void Select(ToolbarToggle selected)
            {
                monitorTab.SetValueWithoutNotify(selected == monitorTab);
                referencesTab.SetValueWithoutNotify(selected == referencesTab);
                ShowTab(selected == monitorTab ? _monitor : _references);
            }

            monitorTab.RegisterValueChangedCallback(_ => Select(monitorTab));
            referencesTab.RegisterValueChangedCallback(_ => Select(referencesTab));

            var search = new ToolbarSearchField { style = { flexShrink = 1f } };
            search.RegisterValueChangedCallback(change =>
            {
                _search = change.newValue;
                RefreshChannels();
            });

            toolbar.Add(monitorTab);
            toolbar.Add(referencesTab);
            toolbar.Add(new ToolbarSpacer { style = { flexGrow = 1f } });
            toolbar.Add(search);
            toolbar.Add(new ToolbarButton(CreateGroup) { text = "New Group" });

            var table = new ToolbarMenu { text = "CSV" };
            table.menu.AppendAction("Export\u2026", _ => ExportTable());
            table.menu.AppendAction("Import\u2026", _ => ImportTable());
            toolbar.Add(table);
            return toolbar;
        }

        private void ShowTab(VisualElement tab)
        {
            _monitor.style.display = tab == _monitor ? DisplayStyle.Flex : DisplayStyle.None;
            _references.style.display = tab == _references ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void CreateGroup()
        {
            ChannelGroup group = ChannelAssets.CreateGroupWithDialog();
            if (group != null)
                Selection.activeObject = group;
        }

        private static void ExportTable()
        {
            string path = EditorUtility.SaveFilePanel("Export Channels", string.Empty, "channels", "csv");
            if (!string.IsNullOrEmpty(path))
                ChannelTable.ExportFile(path);
        }

        private static void ImportTable()
        {
            string path = EditorUtility.OpenFilePanel("Import Channels", string.Empty, "csv");
            if (string.IsNullOrEmpty(path))
                return;

            try
            {
                string csv = File.ReadAllText(path);
                List<ChannelTable.Change> changes = ChannelTable.Import(csv, dryRun: true);
                if (changes.Count == 0)
                {
                    EditorUtility.DisplayDialog("Import Channels", "The file contains no changes.", "OK");
                    return;
                }

                string summary = string.Join("\n", changes.Take(20).Select(change => $"{change.action}  {change.channel}"));
                if (changes.Count > 20)
                    summary += $"\n\u2026and {changes.Count - 20} more";
                if (EditorUtility.DisplayDialog("Import Channels", summary, "Import", "Cancel"))
                    ChannelTable.Import(csv);
            }
            catch (Exception exception) when (exception is ArgumentException || exception is IOException)
            {
                EditorUtility.DisplayDialog("Nothing was imported", exception.Message, "OK");
            }
        }

        private VisualElement CreateMonitor()
        {
            _table = new MultiColumnListView
            {
                itemsSource = _visible,
                fixedItemHeight = 20f,
                showAlternatingRowBackgrounds = AlternatingRowBackground.ContentOnly
            };
            AddColumn("Channel", 200f, ChannelAssets.DisplayName);
            AddColumn("Type", 80f, channel => ChannelTypes.Label(channel.GetType()));
            AddColumn("Value", 140f, channel => channel.DescribeValue());
            AddColumn("Listeners", 70f, channel => channel.ListenerCount.ToString(),
                // Raised, but nobody heard it.
                channel => Application.isPlaying && channel.ListenerCount == 0 && channel.RaiseCount > 0);
            AddColumn("Raised", 60f, channel => channel.RaiseCount.ToString());
            AddColumn("Last", 70f, channel =>
                channel.RaiseCount > 0 ? $"{Time.realtimeSinceStartup - channel.LastRaiseTime:0.0}s ago" : string.Empty);
            _table.selectionChanged += _ => ShowDetails();

            _details = new ScrollView { style = { paddingLeft = 6f, paddingRight = 6f, paddingTop = 6f } };

            var split = new TwoPaneSplitView(1, 220f, TwoPaneSplitViewOrientation.Vertical) { style = { flexGrow = 1f } };
            split.Add(_table);
            split.Add(_details);
            return split;
        }

        private void AddColumn(string title, float width, Func<ChannelBase, string> getText, Func<ChannelBase, bool> isWarning = null)
        {
            _table.columns.Add(new Column
            {
                title = title,
                width = width,
                makeCell = () => new Label { style = { unityTextAlign = TextAnchor.MiddleLeft, paddingLeft = 4f } },
                bindCell = (cell, index) =>
                {
                    ChannelBase channel = _visible[index];
                    ((Label)cell).text = channel != null ? getText(channel) : string.Empty;
                    if (isWarning != null)
                        cell.style.color = channel != null && isWarning(channel) ? ChannelLiveView.WarningColor : new StyleColor(StyleKeyword.Null);
                }
            });
        }

        private void RefreshChannels()
        {
            if (_table == null)
                return;

            var selected = _table.selectedItem as ChannelBase;
            _visible.Clear();
            _visible.AddRange(ChannelAssets.Groups
                .SelectMany(ChannelAssets.ChannelsOf)
                .Where(channel => ChannelAssets.DisplayName(channel).IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0));
            _table.RefreshItems();

            int index = selected != null ? _visible.IndexOf(selected) : -1;
            if (index >= 0)
                _table.SetSelectionWithoutNotify(new[] { index });
            else
                _table.ClearSelection();
        }

        private void ShowDetails()
        {
            _details.Clear();
            var channel = _table.selectedItem as ChannelBase;
            if (channel == null)
                return;

            _details.Add(new Label(ChannelAssets.DisplayName(channel))
            {
                style = { unityFontStyleAndWeight = FontStyle.Bold, marginBottom = 2f }
            });
            if (channel.Description.Length > 0)
                _details.Add(new Label(channel.Description) { style = { whiteSpace = WhiteSpace.Normal, marginBottom = 4f } });
            _details.Add(new ChannelLiveView(channel));
        }

        private void OnPlayModeChanged(PlayModeStateChange change)
        {
            if (_table == null || (change != PlayModeStateChange.EnteredPlayMode && change != PlayModeStateChange.EnteredEditMode))
                return;

            _table.RefreshItems();
            ShowDetails();
        }

        private VisualElement CreateReferences()
        {
            var root = new VisualElement { style = { flexGrow = 1f } };
            root.Add(new HelpBox("Searches saved scenes, prefabs and assets under Assets/. Save your changes first.", HelpBoxMessageType.Info));
            root.Add(new Button(Scan) { text = "Search Project" });
            _report = new ScrollView { style = { flexGrow = 1f, paddingLeft = 6f, paddingRight = 6f } };
            root.Add(_report);
            return root;
        }

        private void Scan()
        {
            ReferenceScanner.Report report = ReferenceScanner.ScanProject();
            if (report == null)
                return;

            _report.Clear();
            AddSection("Files with missing channels", report.FilesWithMissingChannels, path => AssetButton(path));
            AddSection("Empty fields in open scenes", ReferenceScanner.FindUnassignedInOpenScenes(), entry =>
                ObjectButton($"{entry.component.name}  \u2192  {entry.component.GetType().Name}.{entry.propertyPath}", entry.component));
            AddSection("Unused channels", report.Usages.Where(usage => usage.Value.Count == 0), usage =>
                ObjectButton(ChannelAssets.DisplayName(usage.Key), usage.Key));

            foreach (KeyValuePair<ChannelBase, SortedSet<string>> usage in report.Usages.Where(usage => usage.Value.Count > 0))
                AddSection(ChannelAssets.DisplayName(usage.Key), usage.Value, path => AssetButton(path));

            if (_report.childCount == 0)
                _report.Add(new Label("The project has no channels yet."));
        }

        private void AddSection<T>(string title, IEnumerable<T> items, Func<T, VisualElement> createRow)
        {
            List<T> list = items.ToList();
            if (list.Count == 0)
                return;

            var foldout = new Foldout { text = $"{title} ({list.Count})", value = false };
            foreach (T item in list)
                foldout.Add(createRow(item));
            _report.Add(foldout);
        }

        private static VisualElement AssetButton(string path) =>
            ObjectButton(path, AssetDatabase.LoadMainAssetAtPath(path));

        private static VisualElement ObjectButton(string text, UnityEngine.Object target) => new Button(() =>
        {
            Selection.activeObject = target;
            EditorGUIUtility.PingObject(target);
        })
        {
            text = text,
            style = { unityTextAlign = TextAnchor.MiddleLeft }
        };
    }
}
