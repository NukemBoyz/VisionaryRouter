using Microsoft.Data.Sqlite;
using VisionaryRouter.Core.Models;
using VisionaryRouter.Server.Data;
using VisionaryRouter.Server.Services;

namespace VisionaryRouter.Tests;

public sealed class PresetStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"visionary-presets-{Guid.NewGuid():N}.db");
    private string BackupPath => _path + ".backup";

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { _path, _path + "-wal", _path + "-shm", BackupPath }) File.Delete(file);
    }

    private DeviceStore OpenStore(string? path = null)
    {
        var store = new DeviceStore(path ?? _path);
        store.Initialize();
        return store;
    }

    private RoutingConfigurationStore Open() => new(OpenStore());

    [Fact]
    public void Editing_a_preset_keeps_its_id_and_its_place()
    {
        Guid encoder = Guid.NewGuid(), north = Guid.NewGuid(), south = Guid.NewGuid();
        var presets = Open();
        var first = presets.SavePreset("First", [new(north, encoder)]);
        presets.SavePreset("Second", [new(south, encoder)]);

        Assert.NotNull(presets.UpdatePreset(first.Id, " Renamed ", [new(north, encoder), new(south, encoder), new(south, encoder)]));

        var saved = Open().Presets();
        Assert.Equal(["Renamed", "Second"], saved.Select(p => p.Name));
        Assert.Equal(first.Id, saved[0].Id);
        Assert.Equal([north, south], saved[0].Routes.Select(r => r.DecoderId));
    }

    [Fact]
    public void Editing_a_preset_that_was_deleted_changes_nothing()
    {
        var presets = Open();
        Assert.Null(presets.UpdatePreset(Guid.NewGuid(), "Gone", [new(Guid.NewGuid(), Guid.NewGuid())]));
        Assert.Empty(presets.Presets());
    }

    [Fact]
    public void Presets_keep_the_order_they_are_given()
    {
        var presets = Open();
        var ids = new[] { "A", "B", "C" }.Select(n => presets.SavePreset(n, [new(Guid.NewGuid(), Guid.NewGuid())]).Id).ToArray();

        Assert.True(presets.ReorderPresets([ids[2], ids[0], ids[1]]));
        Assert.Equal(["C", "A", "B"], Open().Presets().Select(p => p.Name));

        // A list made before someone else added or deleted one must not lose a preset.
        Assert.False(presets.ReorderPresets([ids[0], ids[1]]));
        Assert.False(presets.ReorderPresets([ids[0], ids[0], ids[1]]));
        Assert.Equal(["C", "A", "B"], Open().Presets().Select(p => p.Name));
    }

    [Fact]
    public void The_preset_in_use_is_remembered()
    {
        var preset = Open().SavePreset("Show", [new(Guid.NewGuid(), Guid.NewGuid())]);
        Assert.Null(Open().ActivePreset);
        Open().ActivePreset = preset.Id;
        Assert.Equal(preset.Id, Open().ActivePreset);
    }

    [Fact]
    public void Clearing_everything_leaves_only_what_is_asked_for_and_the_backup_has_it_all()
    {
        var store = OpenStore();
        store.Upsert(new Device { Id = Guid.NewGuid(), Name = "Lectern", Type = DeviceType.Encoder, IpAddress = "10.0.0.10" });
        store.SetSetting("ActiveWebPort", "8088");
        store.SetSetting("AdminPasswordHash", "secret");
        new RoutingConfigurationStore(store).SavePreset("Show", [new(Guid.NewGuid(), Guid.NewGuid())]);

        store.BackupTo(BackupPath);
        store.ClearAll(keepSettings: "ActiveWebPort");

        Assert.Empty(store.LoadAll());
        Assert.Empty(Open().Presets());
        Assert.Null(store.GetSetting("AdminPasswordHash"));
        Assert.Equal("8088", store.GetSetting("ActiveWebPort"));

        var backup = OpenStore(BackupPath);
        Assert.Equal("Lectern", Assert.Single(backup.LoadAll()).Name);
        Assert.Equal("Show", Assert.Single(new RoutingConfigurationStore(backup).Presets()).Name);
    }
}
