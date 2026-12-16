using System.Windows.Threading;

namespace RecoverDesk.App;

// Opt-in measurement with an empty profile. Only timings and process counters leave the window.
internal static class StartupProbe
{
    internal static long Now => (long)(System.Diagnostics.Stopwatch.GetTimestamp() * (1000d / System.Diagnostics.Stopwatch.Frequency));
    internal static void Observe(MainWindow window,long entry,long settings,long constructed)
    {
        window.Title="CHRONOAERIS · Profile";
        window.ContentRendered+=Rendered;
        async void Rendered(object? sender,EventArgs args)
        {
            window.ContentRendered-=Rendered;
            long shown=Now;
            await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.SystemIdle);
            var view=window.Browser;
            if(!view.Query.IsVisible || !view.Query.IsEnabled || view.Query.IsReadOnly) return;
            var done=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            view.QueryRendered=()=>{if(view.Query.Text=="bench-92") done.TrySetResult();};
            view.Query.Text="bench-92";
            await done.Task;
            view.QueryRendered=null;
            await window.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            if(!view.Empty.IsVisible || view.Query.Text!="bench-92" || view.Status.Text.Length==0) return;
            long ready=Now;
            long allocated=GC.GetTotalAllocatedBytes();
            var assemblies=AppDomain.CurrentDomain.GetAssemblies().Length;
            window.Title=$"Ready|{entry}|{settings}|{constructed}|{shown}|{ready}|{allocated}|{assemblies}|{GC.CollectionCount(0)}|{GC.CollectionCount(1)}|{GC.CollectionCount(2)}";
        }
    }
}
