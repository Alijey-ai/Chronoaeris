using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RecoverDesk.Core;

namespace RecoverDesk.App;

public partial class Explorer
{
    private Evidence[]? ComparePair()
    {
        var selected=Moments.SelectedItems.OfType<EventView>().Select(x=>x.Event.Item).Distinct().Take(3).ToArray();
        if(!Shield && selected.Length==1 && _pin!=null && _pin!=selected[0]) selected=[_pin,selected[0]];
        return selected.Length==2 && selected.All(s=>s.CanCopy)?selected:null;
    }
    private async void CompareClick(object sender,RoutedEventArgs e)
    {
        if(ComparePair() is not {} pair) return;
        await Work(async token=>
        {
            Activity.Text="Smart Compare…";
            var en=_english;
            var result=await Task.Run(()=>SmartCompare.Compare(pair[0],pair[1],en,token),token);
            token.ThrowIfCancellationRequested();
            if(!_stopped) new CompareWindow(pair[0],pair[1],result,en){Owner=Owner}.ShowDialog();
        },false);
    }

    private string[] SelectedPaths()=>Moments.SelectedItems.OfType<EventView>().Where(v=>v.Event.Finding.Choice!=Decision.Rejected &&
        v.Event.Item is {Current:{Folder:false}} item && item.Path==item.Current.Path && !v.Event.Finding.Backup && !v.Event.Finding.Deleted)
        .Select(v=>v.Event.Item.Path).Distinct(LocalPaths.Comparer).ToArray();
    private void ProtectSelection(object sender,RoutedEventArgs e)
    {
        var paths=SelectedPaths();
        if(paths.Length>64 || Model.Profile.WatchFiles.Concat(paths).Distinct(LocalPaths.Comparer).Count()>64)
        {Notify(T("Limite de 64 fichiers. Sélectionnez des dossiers dans Protection.","64-file limit. Choose folders under Protection."));return;}
        Model.ProtectFiles(paths);
    }

    private async Task RestoreProject()
    {
        if(Investigation.Active || _work!=null) return;
        bool selected=Moments.SelectedItems.Count>1;
        if(!selected && Moments.Items.Count>1)
        {
            var answer=MessageBox.Show(Owner,T("Restaurer tout le projet affiché ? Choisissez Non pour la seule ligne sélectionnée.",
                "Restore the entire displayed project? Choose No for the selected row only."),"CHRONOAERIS",MessageBoxButton.YesNoCancel,MessageBoxImage.Question,MessageBoxResult.Cancel);
            if(answer==MessageBoxResult.Cancel) return;
            selected=answer==MessageBoxResult.No;
        }
        var rows=(selected?Moments.SelectedItems:Moments.Items).OfType<EventView>().Select(v=>v.Event.Finding).ToArray();
        int count=rows.Count(f=>f.Available && f.Choice!=Decision.Rejected);
        if(rows.Length==0 || MessageBox.Show(Owner,
            (selected?T("Sélection","Selection"):T("Tous les résultats visibles","All displayed results"))+
            $" · {rows.Length}\n{count} "+T("copies prévues, y compris les liens incertains. Les rejets sont exclus. Un rapport local sera créé. Continuer ?",
            "copies planned, including uncertain links. Rejected items are excluded. A local report will be created. Continue?"),
            "CHRONOAERIS",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes) return;
        string? folder=WorkspaceDialogs.Browse(Owner,T("Dossier parent","Parent folder"),null,false).FirstOrDefault();
        if(folder==null) return;
        await Work(async token=>
        {
            bool en=_english;
            var result=await Task.Run(()=>ProjectRecovery.Restore(rows,folder,en,token),token);
            if(!_stopped) MessageBox.Show(Owner,$"{result.Copied} "+T("copies vérifiées","verified copies")+
                $" · {result.Missing} "+T("manquants ou échecs","missing or failed")+"\n"+result.Report,"CHRONOAERIS");
        },false);
    }

    private int _graphPage;
    private double _zoom=0.9;
    private const int PageSize=48;
    private void GraphClick(object sender,RoutedEventArgs e)
    {
        bool open=GraphPanel.Visibility!=Visibility.Visible;
        GraphPanel.Visibility=open?Visibility.Visible:Visibility.Collapsed;
        Graph.Content=open?T("Liste","List"):T("Graphe","Graph");
        if(open) { _graphPage=0; DrawGraph(); }
    }
    private void ZoomIn(object sender,RoutedEventArgs e)=>Scale(0.1);
    private void ZoomOut(object sender,RoutedEventArgs e)=>Scale(-0.1);
    private void Scale(double delta)
    {
        _zoom=Math.Clamp(_zoom+delta,0.5,2);
        Map.LayoutTransform=new ScaleTransform(_zoom,_zoom);
    }
    private void Earlier(object sender,RoutedEventArgs e){ _graphPage--; DrawGraph(); }
    private void Later(object sender,RoutedEventArgs e){ _graphPage++; DrawGraph(); }
    private void DrawGraph()
    {
        Map.Children.Clear();
        if(Map.Parent is ScrollViewer viewer) viewer.ScrollToHome();
        var views=Moments.Items.OfType<EventView>().ToDictionary(v=>v.Event.Finding);
        var nodes=ProjectRecovery.Associate(views.Keys,default);
        int pages=Math.Max(1,(nodes.Length+PageSize-1)/PageSize);
        _graphPage=Math.Clamp(_graphPage,0,pages-1);
        PageNumber.Text=$"{_graphPage+1} / {pages}";
        var slice=nodes.Skip(_graphPage*PageSize).Take(PageSize).ToArray();
        Map.Height=Math.Max(120,slice.Length*77+24);
        Scale(0);
        void Line(double a,double b,double c,double d,string color)
        {
            var curve=new StreamGeometry();
            using(var path=curve.Open())
            {
                path.BeginFigure(new Point(a,b),false,false);
                path.BezierTo(new Point(a+22,b),new Point(c-22,d),new Point(c,d),true,false);
            }
            curve.Freeze();
            var line=new System.Windows.Shapes.Path{Data=curve,StrokeThickness=1.7,IsHitTestVisible=false};
            line.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,color);
            Map.Children.Add(line);
            var port=new System.Windows.Shapes.Ellipse{Width=9,Height=9,StrokeThickness=2,IsHitTestVisible=false};
            port.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,"Surface");
            port.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty,color);
            Canvas.SetLeft(port,c-10); Canvas.SetTop(port,d-4.5);
            Map.Children.Add(port);
        }
        void Card(double x,double y,double width,string title,string sub,string tip,Action? action,string tint)
        {
            var stack=new StackPanel{Width=width-28};
            var first=new TextBlock{Text=title,FontSize=14,FontWeight=FontWeights.SemiBold,TextTrimming=TextTrimming.CharacterEllipsis};
            var second=new TextBlock{Text=sub,FontSize=12,Margin=new Thickness(0,4,0,0),TextTrimming=TextTrimming.CharacterEllipsis};
            second.SetResourceReference(ForegroundProperty,"Muted");
            stack.Children.Add(first);stack.Children.Add(second);
            FrameworkElement card;
            if(action!=null)
            {
                var button=new Button{Content=stack,Padding=new Thickness(6)};
                button.Click+=(_,_)=>action();
                button.SetResourceReference(BackgroundProperty,tint);
                card=button;
            }
            else
            {
                var box=new Border{Child=stack,Padding=new Thickness(9),CornerRadius=new CornerRadius(11),BorderThickness=new Thickness(1)};
                box.SetResourceReference(Border.BackgroundProperty,tint);
                box.SetResourceReference(Border.BorderBrushProperty,tint=="Pale"?"Accent":tint=="BlueWash"?"Orbit":"Line");
                card=box;
            }
            card.ToolTip=tip;
            card.Width=width;card.Height=58;
            Canvas.SetLeft(card,x);Canvas.SetTop(card,y-29);
            Map.Children.Add(card);
        }
        double y=47;
        foreach(var group in slice.GroupBy(n=>n.Folder,LocalPaths.Comparer))
        {
            double center=y+(group.Count()-1)*38.5;
            string title=group.Key.Length==0?T("Traces","Records"):Path.GetFileName(group.Key);
            Card(12,center,172,title,$"{group.Count()} "+T("sur cette page","on page"),group.Key,null,"BlueWash");
            foreach(var node in group)
            {
                var f=node.File;
                var v=views[f];
                Line(184,center,222,y,"Orbit");
                Card(222,y,250,v.Title,v.Subtitle,v.Hint,()=>{
                    Moments.SelectedItem=v;
                    GraphClick(this,new());
                    Moments.ScrollIntoView(v);
                },"Surface");
                bool linked=f.Related || (node.Parent!="" && f.Choice!=Decision.Rejected);
                Line(472,y,512,y,linked?"Accent":"Muted");
                Card(512,y,206,node.Parent!=""?T("Identique","Identical"):v.Badge,
                    node.Parent!=""?node.Parent:linked?_pin?.Name??v.State:v.State,f.Link.Reason,null,linked?"Pale":"Wash");
                y+=77;
            }
        }
    }
}
