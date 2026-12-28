using System.Windows;
using System.Windows.Threading;
using ModbusMonitor.ViewModels;

namespace ModbusMonitor;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;
    private readonly DispatcherTimer _timer;

    public MainWindow()
    {
        InitializeComponent();

        _vm = new MainViewModel();
        DataContext = _vm;

        _vm.AttachPlots(TempPlot, PressurePlot, FlowPlot, PowerDonut);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => _vm.Tick();
        _timer.Start();

        Loaded += async (_, _) => await _vm.InitializeAsync();
    }

    protected override async void OnClosed(EventArgs e)
    {
        _timer.Stop();
        await _vm.DisposeAsync();
        base.OnClosed(e);
    }
}