using System.Windows;
using RecoverDesk.Core;

namespace RecoverDesk.App;

public partial class CompareWindow : Window
{
    private readonly Comparison _comparison;
    public CompareWindow(Evidence left,Evidence right,Comparison result,bool english)
    {
        _comparison=result;
        InitializeComponent();
        string T(string fr,string en)=>english?en:fr;
        First.Text=left.Name;
        Second.Text=right.Name;
        First.ToolTip=left.Path;
        Second.ToolTip=right.Path;
        OnlyChanges.Content=T("Différences seules","Changes only");
        Summary.Text=result.BytesDifferent<0?T("Comparaison par empreintes","Hash comparison"):
            $"{result.BytesDifferent:N0} "+T("octets différents par position","bytes differ by position");
        Limits.Text=(result.Limited?T("Lecture partielle ou limite atteinte. ","Partial read or limit reached. "):"")+
            T("Comparaison locale des éléments lisibles. Les décalages binaires ne mesurent pas l’importance d’un changement. Aucun rendu DWG ni calcul de formule.",
            "Local comparison of readable fields. Byte changes do not measure significance. No DWG rendering or formula evaluation.");
        Refresh(this,new());
    }
    private void Refresh(object sender,RoutedEventArgs e)=>
        Differences.ItemsSource=_comparison.Rows.Where(r=>OnlyChanges.IsChecked!=true || r.Changed).ToArray();
}
