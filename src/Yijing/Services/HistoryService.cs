using System.IO;
using System.Text.Json;
using Yijing.Models;

namespace Yijing.Services;

public sealed class HistoryService
{
    private readonly object _gate = new();
    private readonly JsonSerializerOptions _json = new() { WriteIndented = true };
    private readonly List<HistoryEntry> _entries = new();

    public event EventHandler? Changed;

    public HistoryService()
    {
        Load();
    }

    public IReadOnlyList<HistoryEntry> GetRecent(int count = 50)
    {
        lock (_gate)
        {
            return _entries
                .OrderByDescending(entry => entry.Timestamp)
                .Take(Math.Clamp(count, 1, 50))
                .ToArray();
        }
    }

    public void Add(HistoryEntry entry)
    {
        lock (_gate)
        {
            _entries.Add(entry);
            Trim();
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Clear()
    {
        lock (_gate)
        {
            _entries.Clear();
            Save();
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Load()
    {
        try
        {
            AppPaths.Ensure();
            if (!File.Exists(AppPaths.HistoryPath))
                return;
            var json = File.ReadAllText(AppPaths.HistoryPath);
            var loaded = JsonSerializer.Deserialize<List<HistoryEntry>>(json, _json);
            if (loaded is not null)
            {
                _entries.AddRange(loaded);
                Trim();
            }
        }
        catch (Exception ex)
        {
            Logger.Error("History.Load", ex);
        }
    }

    private void Trim()
    {
        if (_entries.Count <= 50)
            return;

        var keep = _entries
            .OrderByDescending(entry => entry.Timestamp)
            .Take(50)
            .ToList();
        _entries.Clear();
        _entries.AddRange(keep);
    }

    private void Save()
    {
        try
        {
            AppPaths.Ensure();
            var json = JsonSerializer.Serialize(_entries.OrderByDescending(entry => entry.Timestamp), _json);
            var temp = AppPaths.HistoryPath + ".tmp";
            File.WriteAllText(temp, json);
            if (File.Exists(AppPaths.HistoryPath))
                File.Replace(temp, AppPaths.HistoryPath, null);
            else
                File.Move(temp, AppPaths.HistoryPath);
        }
        catch (Exception ex)
        {
            Logger.Error("History.Save", ex);
        }
    }
}
