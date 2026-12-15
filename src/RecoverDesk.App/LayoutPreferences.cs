using System.ComponentModel;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Data;
using RecoverDesk.Core;

namespace RecoverDesk.App;

// Store only display preferences, never a path from a result, query, or selection.
internal enum MotionPreference { Windows, Animated, Reduced }

internal sealed record LayoutPreferences(bool Compact=false, bool Dark=false, bool English=true,
    bool Preview=false, double PreviewWidth=288, ColumnLayout[]? Files=null, ColumnLayout[]? Recovery=null,
    MotionPreference Motion=MotionPreference.Windows, bool ShowPath=true)
{
    private const string FileName="layout-v2.json";
    public static LayoutPreferences Load(string? directory)
    {
        if (directory is null || Investigation.Active) return new();
        try
        {
            var file=Path.Combine(directory,FileName);
            if (File.Exists(file) && LocalPaths.SafeExisting(file) && new FileInfo(file).Length<=16384)
                return JsonSerializer.Deserialize<LayoutPreferences>(File.ReadAllBytes(file)) ?? new();
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or
            ArgumentException or System.Security.SecurityException) { }
        return new();
    }

    public bool Save(string? directory)
    {
        if (directory is null || Investigation.Active) return true;
        try
        {
            LocalPaths.CreateSafeDirectory(directory);
            string path=Path.Combine(directory,FileName);
            if (File.Exists(path) && !LocalPaths.SafeExisting(path)) return false;
            string temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".layout");
            try
            {
                using (var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    JsonSerializer.Serialize(file,this);
                    file.Flush(true);
                }
                File.Move(temp,path,true);
            }
            finally { File.Delete(temp); }
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
        { return false; }
    }
}

internal sealed record ColumnLayout(double Value,DataGridLengthUnitType Unit,int Position,ListSortDirection? Sort)
{
    public static ColumnLayout[] Read(DataGrid grid) => grid.Columns.Select(c =>
        new ColumnLayout(c.Width.Value,c.Width.UnitType,c.DisplayIndex,c.SortDirection)).ToArray();

    public static void Restore(DataGrid grid,ColumnLayout[]? data)
    {
        if (data==null || data.Length!=grid.Columns.Count || data.Any(x=>x==null ||
            !Enum.IsDefined(x.Unit) || x.Value is <=0 or >4096 || (x.Sort!=null && !Enum.IsDefined(x.Sort.Value))) ||
            !data.Select(x=>x.Position).Order().SequenceEqual(Enumerable.Range(0,data.Length))) return;
        foreach(int i in Enumerable.Range(0,data.Length).OrderBy(i=>data[i].Position))
        {
            grid.Columns[i].Width=new DataGridLength(data[i].Value,data[i].Unit);
            grid.Columns[i].DisplayIndex=data[i].Position;
        }
        ApplySort(grid,data);
    }

    public static void ApplySort(DataGrid grid,ColumnLayout[]? data)
    {
        if (grid.ItemsSource==null || data==null || data.Length!=grid.Columns.Count) return;
        var view=CollectionViewSource.GetDefaultView(grid.ItemsSource);
        if (!view.CanSort) return;
        using (view.DeferRefresh())
        {
            view.SortDescriptions.Clear();
            for (int i=0;i<data.Length;i++)
            {
                var column=grid.Columns[i];
                column.SortDirection=data[i].Sort;
                if (data[i].Sort is {} direction && !string.IsNullOrEmpty(column.SortMemberPath))
                    view.SortDescriptions.Add(new SortDescription(column.SortMemberPath,direction));
            }
        }
    }
}
