using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;

namespace VisionaryRouter.Desktop;

// The Groups & presets page.
public sealed partial class RouterWindow
{
    sealed class Saved
    {
        public Guid Id { get; set; }
        public string Name { get; set; } = "";
        public Guid[] DecoderIds { get; set; } = [];
        public JsonElement[] Routes { get; set; } = [];
        public override string ToString() => Routes.Length > 0 ? $"{Name}   ·   {Ui.Plural(Routes.Length, "route")}"
            : DecoderIds.Length > 0 ? $"{Name}   ·   {Ui.Plural(DecoderIds.Length, "destination")}" : Name;
    }

    async Task<FrameworkElement> BuildSavedPage()
    {
        var layout = new DockPanel { Margin = PageMargin };
        var header = PageHeader("Groups & presets", "Save what you use often, so a show change is two clicks.");
        DockPanel.SetDock(header, Dock.Top);
        layout.Children.Add(header);

        var groups = new ListBox();
        var presets = new ListBox();
        async Task Reload()
        {
            groups.ItemsSource = await http.GetFromJsonAsync<List<Saved>>("/api/groups");
            presets.ItemsSource = await http.GetFromJsonAsync<List<Saved>>("/api/presets");
        }

        // Groups: a named set of destinations.
        var useGroup = Ui.Button("Use group", async () =>
        {
            if (groups.SelectedItem is not Saved group || busy) return;
            selected.Clear();
            foreach (var id in group.DecoderIds.Where(id => devices.Any(d => d.Id == id && d.Enabled))) selected.Add(id);
            Render();
            await Navigate("route");
        }, "Primary");
        var deleteGroup = Ui.Button("Delete", async () =>
        {
            if (groups.SelectedItem is not Saved group) return;
            if (!Ui.Confirm(this, "Delete group?", $"“{group.Name}” will be deleted. Live routes are not changed.", "Delete", danger: true)) return;
            await Run(async () => { await Send(HttpMethod.Delete, $"/api/groups/{group.Id}"); await Reload(); });
        });
        var groupName = new TextBox { Tag = "Name for a new group" };
        var saveGroup = Ui.Button("Save group", async () => await Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(groupName.Text)) throw new Exception("Give the group a name first.");
            if (selected.Count == 0) throw new Exception("Pick the destinations on the Route page first, then save them as a group here.");
            await Post("/api/groups", new { name = groupName.Text.Trim(), decoderIds = selected.ToArray() });
            groupName.Text = "";
            await Reload();
        }));
        var groupHint = Ui.Muted("");
        var groupCard = SavedCard("Destination groups", "A group is a set of destinations you pick together, such as every lobby screen.",
            groups, [useGroup, deleteGroup], groupName, saveGroup, groupHint);

        // Presets: which source every destination shows.
        var recall = Ui.Button("Recall", async () =>
        {
            if (presets.SelectedItem is not Saved preset) return;
            if (!Ui.Confirm(this, "Recall preset?", $"Every destination in “{preset.Name}” switches to the source saved for it.", "Recall")) return;
            await Run(async () =>
            {
                var result = await Post($"/api/presets/{preset.Id}/recall", new { });
                int ok = Count(result, "successCount"), failed = Count(result, "failureCount");
                Ui.Notice(this, failed == 0 ? "Preset recalled" : "Preset recalled with problems",
                    failed == 0 ? $"“{preset.Name}” is live on {Ui.Plural(ok, "destination")}." : $"{ok} of {ok + failed} destinations switched. Check the offline devices on the Route page.",
                    failed == 0 ? "Good" : "Bad");
            });
        }, "Primary");
        var deletePreset = Ui.Button("Delete", async () =>
        {
            if (presets.SelectedItem is not Saved preset) return;
            if (!Ui.Confirm(this, "Delete preset?", $"“{preset.Name}” will be deleted. Live routes are not changed.", "Delete", danger: true)) return;
            await Run(async () => { await Send(HttpMethod.Delete, $"/api/presets/{preset.Id}"); await Reload(); });
        });
        var presetName = new TextBox { Tag = "Name for a new preset" };
        var savePreset = Ui.Button("Save preset", async () => await Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(presetName.Text)) throw new Exception("Give the preset a name first.");
            var routes = LiveRoutes();
            if (routes.Length == 0) throw new Exception("No destination is showing a known source right now, so there is nothing to save.");
            await Post("/api/presets", new { name = presetName.Text.Trim(), routes });
            presetName.Text = "";
            await Reload();
        }));
        var presetHint = Ui.Muted("");
        var presetCard = SavedCard("Routing presets", "A preset remembers which source every destination is showing right now.",
            presets, [recall, deletePreset], presetName, savePreset, presetHint);

        var columns = new Grid();
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
        columns.ColumnDefinitions.Add(new ColumnDefinition());
        columns.Children.Add(groupCard);
        Grid.SetColumn(presetCard, 2);
        columns.Children.Add(presetCard);
        layout.Children.Add(columns);

        void Update()
        {
            useGroup.IsEnabled = deleteGroup.IsEnabled = groups.SelectedItem != null && !busy;
            recall.IsEnabled = deletePreset.IsEnabled = presets.SelectedItem != null && !busy;
            saveGroup.IsEnabled = savePreset.IsEnabled = !busy;
            groupHint.Text = selected.Count == 0 ? "Saves the destinations picked on the Route page. None are picked yet."
                : $"Saves the {Ui.Plural(selected.Count, "destination")} picked on the Route page.";
            presetHint.Text = $"Saves the live routes: {Ui.Plural(LiveRoutes().Length, "destination")} showing a known source.";
        }
        groups.SelectionChanged += (_, _) => Update();
        presets.SelectionChanged += (_, _) => Update();
        pageRefresh = Update;
        await Reload();
        Update();
        return layout;
    }

    /// <summary>Every decoder that reports following an encoder this router knows.</summary>
    object[] LiveRoutes() => devices
        .Where(d => d.IsDecoder && devices.Any(e => e.IsEncoder && e.IpAddress == d.CurrentEncoderIp))
        .Select(d => (object)new { decoderId = d.Id, encoderId = devices.First(e => e.IsEncoder && e.IpAddress == d.CurrentEncoderIp).Id })
        .ToArray();

    static Border SavedCard(string title, string explanation, ListBox list, Button[] actions, TextBox name, Button save, TextBlock hint)
    {
        var layout = new DockPanel();
        var top = new StackPanel();
        CardHeading(title, explanation, top);
        DockPanel.SetDock(top, Dock.Top);
        layout.Children.Add(top);

        var bottom = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
        var actionRow = Ui.Row(actions);
        bottom.Children.Add(actionRow);
        bottom.Children.Add(new Border { Height = 1, Background = Ui.B("Line"), Margin = new Thickness(0, 2, 0, 10) });
        var saveRow = new DockPanel();
        save.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(save, Dock.Right);
        saveRow.Children.Add(save);
        saveRow.Children.Add(name);
        bottom.Children.Add(saveRow);
        hint.Margin = new Thickness(0, 6, 0, 0);
        bottom.Children.Add(hint);
        DockPanel.SetDock(bottom, Dock.Bottom);
        layout.Children.Add(bottom);

        list.MinHeight = 70;
        layout.Children.Add(list);
        return Ui.Card(layout);
    }
}
