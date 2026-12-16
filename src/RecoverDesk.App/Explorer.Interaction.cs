using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using RecoverDesk.Core;

namespace RecoverDesk.App;

public sealed class FileVisual : IValueConverter
{
    public object Convert(object value,Type target,object parameter,CultureInfo culture)
    {
        if (value is not Evidence row) return DependencyProperty.UnsetValue;
        if (parameter as string=="size")
        {
            if (row.Current?.Folder==true || row.Length==0 && !row.CanCopy) return "—";
            return Display.Size(row.Length);
        }
        var (icon,color)=row.Current?.Folder==true ? ("Folder","#BE872A") :
            Path.GetExtension(row.Name).ToLowerInvariant() switch
            {
                ".xlsx" or ".xls" or ".csv" or ".xlsm" => ("Excel","#269A74"),
                ".pdf" => ("Pdf","#E16D60"),
                ".dwg" or ".dxf" or ".bak" or ".sv$" => ("Cad","#B180DE"),
                ".png" or ".jpg" or ".jpeg" or ".svg" => ("Image","#CF8852"),
                ".doc" or ".docx" => ("Word","#478BDC"),
                _ => ("Empty","#7597B5")
            };
        return parameter as string=="shape"?Application.Current.FindResource("Icon"+icon):
            new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
    }
    public object ConvertBack(object value,Type target,object parameter,CultureInfo culture)=>Binding.DoNothing;
}

public partial class Explorer
{
    private readonly DispatcherTimer _hide=new(DispatcherPriority.Normal){Interval=TimeSpan.FromSeconds(3)};
    private ColumnLayout[]? _defaults;
    internal string Page=>_page;
    internal bool ShowPath { get;private set;}=true;
    internal bool PreviewVisible=>Inspector.Visibility==Visibility.Visible;
    internal double PreferredWidth {get;private set;}=288;

    internal void Restore(LayoutPreferences layout)
    {
        _defaults=ColumnLayout.Read(Table);
        ColumnLayout.Restore(Table,layout.Files);
        ShowPath=layout.ShowPath;
        UpdatePath();
        PreferredWidth=Math.Clamp(layout.PreviewWidth,220,600);
        if(layout.Preview) TogglePreview(false);
        Query.IsKeyboardFocusWithinChanged+=(_,e)=>
        {
            double to=(bool)e.NewValue?1:0;
            double from=QueryHalo.Opacity;
            QueryHalo.BeginAnimation(OpacityProperty,null);
            QueryHalo.Opacity=to;
            if(!Interaction.Reduced(this))
                QueryHalo.BeginAnimation(OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(from,to,
                    TimeSpan.FromMilliseconds(145)){FillBehavior=System.Windows.Media.Animation.FillBehavior.Stop});
        };
        foreach(var panel in new FrameworkElement[]{Inspector,CaseInspector,GraphPanel,Notice,BusyBar})
            panel.IsVisibleChanged+=(_,e)=>{if((bool)e.NewValue) Interaction.Reveal(panel);};
        _hide.Tick+=(_,_)=>{ _hide.Stop(); Notice.Visibility=Visibility.Collapsed; };
    }

    internal void Notify(string message)
    {
        if (_stopped) return;
        _hide.Stop();
        Message.Text=message;
        Notice.Visibility=Visibility.Visible;
        _hide.Start();
    }

    private void UpdatePath()
    {
        // In a narrow split view the inspector still exposes the complete path.
        bool fits=!PreviewVisible || Table.ActualWidth>=624;
        Table.Columns[4].Visibility=ShowPath && fits?Visibility.Visible:Visibility.Collapsed;
        PathAction.IsEnabled=fits;
        PathAction.Header=!fits ? T("Chemin dans l’aperçu","Path in preview") : ShowPath ?
            T("Masquer la colonne Chemin","Hide path column"):T("Afficher la colonne Chemin","Show path column");
    }
    private void TableSizeChanged(object sender,SizeChangedEventArgs args)=>UpdatePath();
    private void PathClick(object sender,RoutedEventArgs e)
    {
        ShowPath=!ShowPath;
        UpdatePath();
        ((MainWindow)Owner).Remember();
    }
    private void MoreClick(object sender,RoutedEventArgs e)
    {
        More.ContextMenu.Placement=PlacementMode.Bottom;
        More.ContextMenu.PlacementTarget=More;
        More.ContextMenu.IsOpen=true;
    }
    private void ResetLayoutClick(object sender,RoutedEventArgs e)
    {
        ColumnLayout.Restore(Table,_defaults);
        ShowPath=true;
        UpdatePath();
        PreferredWidth=288;
        ResizePreview();
        ((MainWindow)Owner).Remember();
    }
    private void ClearQueryClick(object sender,RoutedEventArgs e) { Query.Clear(); Query.Focus(); }
    private void ExtraClick(object sender,RoutedEventArgs e)
    {
        Advanced.Visibility=Advanced.Visibility==Visibility.Visible ? Visibility.Collapsed:Visibility.Visible;
        UpdateFilters();
    }
    private void ResetClick(object sender,RoutedEventArgs e)
    {
        _changing=true;
        Kind.SelectedIndex=Size.SelectedIndex=Date.SelectedIndex=0;
        Extension.Clear();
        Hidden.IsChecked=Fuzzy.IsChecked=RegexMode.IsChecked=TextMode.IsChecked=false;
        _index?.ForgetText();
        _changing=false;
        RunQuery();
    }
    private string? _filterSurface;
    private void UpdateFilters()
    {
        int count=(Hidden.IsChecked==true?1:0)+(Fuzzy.IsChecked==true?1:0)+
            (RegexMode.IsChecked==true?1:0)+(TextMode.IsChecked==true?1:0);
        string label=T("Filtres","Filters")+(count==0?"":" · "+count);
        if(!Equals(Extra.Content,label)) Extra.Content=label;
        string surface=Advanced.Visibility==Visibility.Visible||count>0?"Pale":"Surface";
        if(_filterSurface!=surface)
        {
            Extra.SetResourceReference(BackgroundProperty,surface);
            _filterSurface=surface;
        }
        Reset.Visibility=count>0 || Extension.Text.Length>0 || Kind.SelectedIndex>0 ||
            Date.SelectedIndex>0 || Size.SelectedIndex>0 ? Visibility.Visible:Visibility.Collapsed;
        ClearQuery.Visibility=Query.Text.Length>0?Visibility.Visible:Visibility.Collapsed;
    }
    private void WorkspaceSizeChanged(object sender,SizeChangedEventArgs e)=>ResizePreview();
    private void ResizePreview()
    {
        if (PreviewColumn==null) return;
        if (!PreviewVisible)
        {
            PreviewColumn.MinWidth=0;
            PreviewColumn.Width=new GridLength(0);
            return;
        }
        PreviewColumn.MinWidth=220;
        PreviewColumn.MaxWidth=Math.Clamp(WorkArea.ActualWidth-455,220,600);
        PreviewColumn.Width=new GridLength(Math.Min(PreferredWidth,PreviewColumn.MaxWidth));
    }
    private void SaveWidth()
    {
        PreferredWidth=Math.Clamp(PreviewColumn.Width.Value,220,600);
        ((MainWindow)Owner).Remember();
    }
    private void PreviewResized(object sender,DragCompletedEventArgs args)=>SaveWidth();
    private void SplitterKey(object sender,KeyEventArgs args)=>SaveWidth();

    internal void TogglePreview(bool persist=true)
    {
        if(IsCase) { InspectClick(this,new()); return; }
        Inspector.Visibility=Divider.Visibility=PreviewVisible?Visibility.Collapsed:Visibility.Visible;
        PreviewToggle.SetResourceReference(BackgroundProperty,PreviewVisible?"Pale":"Surface");
        PreviewToggle.SetResourceReference(ForegroundProperty,PreviewVisible?"Accent":"Ink");
        ResizePreview();
        UpdatePath();
        UpdateSelection();
        if(persist) ((MainWindow)Owner).Remember();
    }

    private void SelectRightClick(object sender,MouseButtonEventArgs args)
    {
        if (args.OriginalSource is DependencyObject source && ItemsControl.ContainerFromElement(Table,source) is DataGridRow row)
        {
            if (!row.IsSelected) Table.SelectedItem=row.Item;
            row.Focus();
        }
    }

    internal void PopulateMenu()
    {
        var menu=Table.ContextMenu;
        menu.Items.Clear();
        void Add(Button action,string key="")
        {
            if (action.Visibility!=Visibility.Visible) return;
            var item=new MenuItem{Header=action.Content,InputGestureText=key,IsEnabled=action.IsEnabled};
            item.Click+=(_,_)=>{ if(action.IsEnabled) action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); };
            menu.Items.Add(item);
        }
        if(Search) { Add(Open,"Enter"); Add(Location); }
        Add(CopyPath,"Ctrl+C"); Add(Copy); Add(History); Add(PreviewToggle,"Alt+P");
    }
    private void FileMenuOpening(object sender,ContextMenuEventArgs e)
    {
        if(Table.SelectedItem==null || (e.CursorLeft>=0 && e.OriginalSource is DependencyObject source &&
            ItemsControl.ContainerFromElement(Table,source) is not DataGridRow)) { e.Handled=true; return; }
        PopulateMenu();
    }
    private void TableKey(object sender,KeyEventArgs e)
    {
        if(e.Key==Key.C && Keyboard.Modifiers==ModifierKeys.Control && CopyPath.IsEnabled)
        { CopyPathClick(sender,e); e.Handled=true; }
        if(e.Key==Key.Enter && Keyboard.Modifiers==ModifierKeys.None && Open.IsEnabled)
        { Launch(false); e.Handled=true; }
    }

    private void ShowMetadata(Evidence? row,bool one)
    {
        DetailScroll.ScrollToHome();
        Metadata.Children.Clear();
        Actions.Visibility=row==null?Visibility.Collapsed:Visibility.Visible;
        Open.Visibility=Location.Visibility=Search?Visibility.Visible:Visibility.Collapsed;
        Details.Text="";
        Details.Visibility=Visibility.Collapsed;
        FileName.Text=row==null?T("Sélectionnez un fichier","Select a file"):
            one?row.Name:T("Sélection multiple","Multiple selection");
        FileState.Text="";
        if (row==null || !one || !PreviewVisible) return;
        FileState.Text=row.Source+"  ·  "+(row.CanExport?T("Copie disponible","Copy available"):
            row.Current?.Folder==true?T("Dossier","Folder"):T("Métadonnées seules","Metadata only"));
        void Field(string name,string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return;
            Metadata.Children.Add(new TextBlock { Text=name,Style=(Style)FindResource("SmallLabel") });
            var field=new TextBox { Text=value, IsReadOnly=true, TextWrapping=TextWrapping.Wrap,
                Background=Brushes.Transparent,BorderThickness=new Thickness(0),Padding=new Thickness(0),
                Margin=new Thickness(-2,2,0,10), IsReadOnlyCaretVisible=true };
            field.SetResourceReference(ForegroundProperty,"Ink");
            System.Windows.Automation.AutomationProperties.SetName(field,name);
            Metadata.Children.Add(field);
        }

        if(row.Current?.Folder!=true && (row.Length>0 || row.CanCopy)) Field(T("Taille","Size"),$"{row.Length:N0} "+T("octets","bytes"));
        Field(T("Date de référence","Reference date"),row.LocalTime?.ToString("g"));
        Field(T("Création","Created"),row.Current?.Created.ToLocalTime().ToString("g"));
        Field(T("Attributs","Attributes"),row.Current?.Attributes.ToString());
        if(row.Runs!=null) Field(T("Segments","Extents"),string.Join("\n",row.Runs.Select(r=>$"0x{r.Start:X} · {r.Count:N0} B")));
        if(row.Hash!=null) Field(T("Décalage","Offset"),$"0x{row.Offset:X}");
        Field("SHA-256",row.Hash??row.Backup?.Sha256);
        Field(T("Diagnostic","Inspection"),row.Backup?.Format.Detail);
        Field(T("Chemin","Path"),row.Path);
    }

    private void BusyState(bool active,string label="")
    {
        BusyBar.Visibility=active?Visibility.Visible:Visibility.Collapsed;
        Busy.IsIndeterminate=active && (Window.GetWindow(this) as MainWindow)?.ReducedMotion!=true;
        Busy.Value=active && !Busy.IsIndeterminate?100:0;
        Activity.Text=label;
        CancelButton.Visibility=BusyBar.Visibility;
    }
}
