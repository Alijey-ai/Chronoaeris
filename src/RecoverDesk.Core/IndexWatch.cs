using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;

namespace RecoverDesk.Core;

// Journal metadata is a consistency signal only. Never import names via a volume handle.
internal readonly record struct JournalCursor(long Id,long First,long Next)
{
    internal bool Lost(JournalCursor now) => now.Id!=Id || Next<now.First || Next>now.Next;

    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    private static extern SafeFileHandle CreateFile(string path,uint access,uint share,IntPtr security,
        uint mode,uint flags,IntPtr template);
    [DllImport("kernel32.dll")]
    private static extern bool DeviceIoControl(SafeFileHandle handle,uint code,IntPtr input,int inputSize,
        [Out] byte[] buffer,int size,out int written,IntPtr overlapped);

    internal static JournalCursor? TryGet(string path)
    {
        if (!LocalPaths.IsLocal(path)) return null;
        using var handle=CreateFile(@"\\.\"+path[..2],0,7,IntPtr.Zero,3,0,IntPtr.Zero);
        if (handle.IsInvalid) return null;
        var data=new byte[128];
        if (!DeviceIoControl(handle,0x900F4,IntPtr.Zero,0,data,data.Length,out int size,IntPtr.Zero) || size<24) return null;
        return new(BitConverter.ToInt64(data),BitConverter.ToInt64(data,8),BitConverter.ToInt64(data,16));
    }
}

public sealed class IndexWatch : IDisposable
{
    private readonly List<FileSystemWatcher> _watchers=[];
    private readonly Dictionary<string,JournalCursor?> _journals=[];
    private readonly string _ignore;
    private long _dirty;
    private readonly object _gate=new();
    private readonly HashSet<string> _changes=new(LocalPaths.Comparer);
    private bool _full;
    public string[]? Drain()
    {
        lock (_gate)
        {
            string[]? paths=_full || _changes.Count==0 ? null : _changes.ToArray();
            _changes.Clear();
            _full=false;
            return paths;
        }
    }
    private DateTime _checked = DateTime.UtcNow;
    public int Active => _watchers.Count;

    public IndexWatch(IEnumerable<string> roots,string ignore)
    {
        _ignore=ignore;
        if (Investigation.Active) return;
        foreach (var path in roots)
        {
            try
            {
                if (!SearchAccess.Safe(path)) continue;
                _journals[path]=JournalCursor.TryGet(path);
                var watcher=new FileSystemWatcher(path) { IncludeSubdirectories=true, InternalBufferSize=32768,
                    NotifyFilter=NotifyFilters.DirectoryName|NotifyFilters.FileName|NotifyFilters.LastWrite|
                        NotifyFilters.Size|NotifyFilters.Attributes|NotifyFilters.Security };
                _watchers.Add(watcher);
                watcher.Created+=Changed;
                watcher.Deleted+=Changed;
                watcher.Changed+=Changed;
                watcher.Renamed+=Changed;
                watcher.Error+=(_,_)=>{ lock (_gate) _full=true; Dirty(); };
                watcher.EnableRaisingEvents=true;
            }
            catch(Exception error) when (LocalPaths.IsIo(error) || error is ArgumentException)
            {
                if (_watchers.LastOrDefault() is {} last && last.Path==path)
                {
                    last.Dispose();
                    _watchers.Remove(last);
                }
            }
        }
    }

    private void Changed(object s,FileSystemEventArgs e)
    {
        if (LocalPaths.Within(e.FullPath,_ignore)) return;
        lock (_gate)
        {
            if (_changes.Count>=2048) _full=true;
            if (!_full)
            {
                _changes.Add(e.FullPath);
                if (e is RenamedEventArgs renamed) _changes.Add(renamed.OldFullPath);
            }
        }
        Dirty();
    }
    private void Dirty() => Interlocked.CompareExchange(ref _dirty,Environment.TickCount64,0);
    public bool CheckDue => Interlocked.Read(ref _dirty)!=0 || DateTime.UtcNow-_checked>=TimeSpan.FromMinutes(1);
    public bool NeedsRefresh()
    {
        var dirty=Interlocked.Read(ref _dirty);
        if (dirty!=0 && Environment.TickCount64-dirty>=1500)
        {
            Interlocked.Exchange(ref _dirty,0);
            return true;
        }
        if (DateTime.UtcNow-_checked < TimeSpan.FromMinutes(1)) return false;
        _checked=DateTime.UtcNow;
        foreach (var (path,previous) in _journals)
        {
            if (!Directory.Exists(path)) return true;
            var next=JournalCursor.TryGet(path);
            if (previous is {} old && (next is not {} now || old.Lost(now))) return true;
            _journals[path]=next;
        }
        return false;
    }

    public void Dispose()
    {
        foreach (var watcher in _watchers) watcher.Dispose();
    }
}
