using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.System.Diagnostics.ToolHelp;

namespace DigisensusRecorder.Capture;

public sealed class ProcessTable
{
    private const int LongestAncestry = 16;

    private readonly Dictionary<uint, (uint Parent, string Name)> processes = [];

    public static ProcessTable Snapshot()
    {
        var table = new ProcessTable();
        using var snapshot = PInvoke.CreateToolhelp32Snapshot_SafeHandle(CREATE_TOOLHELP_SNAPSHOT_FLAGS.TH32CS_SNAPPROCESS, 0);
        if (snapshot.IsInvalid) return table;
        var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf<PROCESSENTRY32W>() };
        if (!PInvoke.Process32FirstW(snapshot, ref entry)) return table;
        do
        {
            table.processes[entry.th32ProcessID] = (entry.th32ParentProcessID, entry.szExeFile.ToString());
        }
        while (PInvoke.Process32NextW(snapshot, ref entry));
        return table;
    }

    public string? Name(uint processId) => processes.TryGetValue(processId, out var process) ? process.Name : null;

    public IEnumerable<uint> WithName(string name) =>
        processes.Where(process => string.Equals(process.Value.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(process => process.Key);

    public IEnumerable<uint> RootsWithName(string name) =>
        WithName(name).Where(processId =>
            !processes.TryGetValue(processes[processId].Parent, out var parent)
            || !string.Equals(parent.Name, name, StringComparison.OrdinalIgnoreCase));

    public IEnumerable<uint> SelfAndAncestors(uint processId)
    {
        var seen = new HashSet<uint>();
        var current = processId;
        while (seen.Count < LongestAncestry && seen.Add(current) && processes.TryGetValue(current, out var process))
        {
            yield return current;
            if (process.Parent == 0) yield break;
            current = process.Parent;
        }
    }
}
