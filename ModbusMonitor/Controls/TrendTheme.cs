using ScottPlot;
using ScottPlot.TickGenerators;
using ScottPlot.WPF;

namespace ModbusMonitor.Controls;

public static class TrendTheme
{
    public static void Init(WpfPlot plot, string yTitle, string hex)
    {
        var p = plot.Plot;
        p.FigureBackground.Color = Color.FromHex("#152534");
        p.DataBackground.Color = Color.FromHex("#152534");
        p.Grid.MajorLineColor = Color.FromHex("#1D3144");
        p.Grid.MinorLineColor = Color.FromHex("#172A3B");

        p.Axes.Bottom.TickLabelStyle.ForeColor = Color.FromHex("#8FAABF");
        p.Axes.Left.TickLabelStyle.ForeColor = Color.FromHex("#8FAABF");
        p.Axes.Bottom.TickLabelStyle.FontSize = 10;
        p.Axes.Left.TickLabelStyle.FontSize = 10;

        p.Axes.Bottom.Label.ForeColor = Color.FromHex("#8FAABF");
        p.Axes.Left.Label.ForeColor = Color.FromHex("#C8D8E6");
        p.Axes.Left.Label.Text = yTitle;
        p.Axes.Left.Label.FontSize = 12;

        p.Axes.DateTimeTicksBottom();
        if (p.Axes.Bottom.TickGenerator is DateTimeAutomatic dtGen)
        {
            dtGen.LabelFormatter = dt => dt.ToString("HH:mm:ss");
        }

        p.Axes.Left.FrameLineStyle.Color = Color.FromHex("#2A4258");
        p.Axes.Bottom.FrameLineStyle.Color = Color.FromHex("#2A4258");
        p.Axes.Left.FrameLineStyle.Width = 1;
        p.Axes.Bottom.FrameLineStyle.Width = 1;
        p.Layout.Frameless();
    }
}