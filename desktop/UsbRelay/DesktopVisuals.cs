using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Linq;

namespace UsbRelayDesktop;

public sealed class FluentIcon : Viewbox
{
    private static readonly Dictionary<string, Geometry> Geometries = new();
    public string Glyph
    {
        set
        {
            if (!Geometries.TryGetValue(value, out var geometry))
            {
                using var stream = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/Fluent/{value}.svg")).Stream;
                var svg = XElement.Load(stream);
                var paths = new GeometryGroup();
                foreach (var element in svg.Elements())
                    paths.Children.Add(Geometry.Parse((string)element.Attribute("d")!));
                var box = ((string)svg.Attribute("viewBox")!).Split(' ');
                geometry = paths;
                geometry.Freeze();
                Geometries[value] = geometry;
                SetDrawing(geometry, double.Parse(box[2], CultureInfo.InvariantCulture));
            }
            else
                SetDrawing(geometry, value.EndsWith("_24_regular", StringComparison.Ordinal) ? 24 : 20);
        }
    }

    public double Size
    {
        set
        {
            Width = value;
            Height = value;
        }
    }

    private void SetDrawing(Geometry geometry, double size)
    {
        var canvas = new Canvas { Width = size, Height = size };
        var path = new Path { Data = geometry };
        path.SetResourceReference(Shape.FillProperty, "Muted");
        canvas.Children.Add(path);
        Child = canvas;
    }

    internal void SetInk(string key)
    {
        if (Child is Canvas { Children: var children } && children[0] is Path path)
            path.SetResourceReference(Shape.FillProperty, key);
    }
}

public sealed class CableDrawing : Viewbox
{
    private readonly Canvas drawing = new() { Width = 440, Height = 166 };
    private readonly TextBlock phoneLabel;

    public CableDrawing()
    {
        Child = drawing;
        StretchDirection = StretchDirection.DownOnly;
        phoneLabel = DesktopLayout.Text("", 14);
        phoneLabel.TextAlignment = TextAlignment.Center;
        phoneLabel.TextTrimming = TextTrimming.CharacterEllipsis;
        SetState("no-phone", UiText.Get("YourPhone"));
    }

    internal void SetState(string screen, string model)
    {
        drawing.Children.Clear();
        bool none = screen == "no-phone";
        bool sharing = screen == "phone_sharing";
        bool connected = sharing || screen == "connected";
        bool waiting = screen is "waiting" or "switching" or "reconnecting";
        string device = connected ? "Accent" : "Muted";
        string cable = screen switch
        {
            "identity-changed" => "Error",
            "usb-permission" or "offline" or "attention" => "Warn",
            _ => device
        };
        Add(Rectangle(136, 88, 8, "Surface", device), 2, 10);
        Stroke("M70 98 V114 M46 115 H94", device, 2.5);
        Add(Rectangle(60, 104, 11, "Surface", device), 366, 4);
        Stroke("M389 14 H403", device, 2.5);

        var globe = new FluentIcon { Glyph = "globe_20_regular", Size = sharing ? 36 : 40 };
        globe.SetInk(device);
        Add(globe, sharing ? 378 : 50, sharing ? 38 : 34);

        string first = "M138 74 H176 C232 74 212 128 268 128";
        Stroke(first + (none ? " H300" : " H372 C388 128 396 124 396 110"), cable, 4, waiting ? .35 : 1);
        if (waiting)
            Stroke(first, "Accent", 4);
        Add(Rectangle(18, 16, 2, waiting ? "Accent" : cable), 138, 66);
        if (none)
        {
            Add(Rectangle(16, 14, 2, cable), 298, 121);
            Add(Rectangle(8, 8, 1, cable), 314, 124);
        }
        else
            Add(Rectangle(14, 13, 2, cable), 389, 107);

        if (connected || cable is "Warn" or "Error")
        {
            Add(Rectangle(22, 22, 11, cable), 309, 117);
            if (connected)
                Stroke(sharing ? "M324 122 L318 128 L324 134" : "M316 122 L322 128 L316 134", "AccentForeground", 1.8);
            else
                Stroke("M320 122 V129 M320 133 V134", "Surface", 2);
        }

        var pcLabel = DesktopLayout.Text(UiText.Get("ThisPc"), 14);
        pcLabel.Width = 140;
        pcLabel.TextAlignment = TextAlignment.Center;
        Add(pcLabel, 0, 147);
        phoneLabel.Text = model;
        phoneLabel.Width = 88;
        Add(phoneLabel, 352, 147);
    }

    private void Add(UIElement item, double x, double y)
    {
        Canvas.SetLeft(item, x);
        Canvas.SetTop(item, y);
        drawing.Children.Add(item);
    }

    private static Rectangle Rectangle(double width, double height, double radius, string fill, string? stroke = null)
    {
        var rectangle = new Rectangle { Width = width, Height = height, RadiusX = radius, RadiusY = radius };
        rectangle.SetResourceReference(Shape.FillProperty, fill);
        if (stroke != null)
        {
            rectangle.StrokeThickness = 2.5;
            rectangle.SetResourceReference(Shape.StrokeProperty, stroke);
        }
        return rectangle;
    }

    private void Stroke(string geometry, string color, double width, double opacity = 1)
    {
        var path = new Path
        {
            Data = Geometry.Parse(geometry),
            StrokeThickness = width,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = opacity
        };
        path.SetResourceReference(Shape.StrokeProperty, color);
        drawing.Children.Add(path);
    }
}

public sealed class TrafficChart : Canvas
{
    private readonly Polygon fill = new() { Opacity = .1 };
    private readonly Polyline download = new() { StrokeThickness = 2 };
    private readonly Polyline upload = new() { StrokeThickness = 2 };
    private readonly Line[] gridlines = new Line[3];
    private readonly TextBlock[] labels = new TextBlock[3];
    private IReadOnlyCollection<(double Down, double Up)> samples = Array.Empty<(double, double)>();

    public TrafficChart()
    {
        for (int i = 0; i < gridlines.Length; i++)
        {
            gridlines[i] = new Line { StrokeThickness = 1 };
            gridlines[i].SetResourceReference(Shape.StrokeProperty, "Outline");
            labels[i] = DesktopLayout.Text("", 11, "Muted");
            Children.Add(gridlines[i]);
            Children.Add(labels[i]);
        }
        fill.SetResourceReference(Shape.FillProperty, "Accent");
        download.SetResourceReference(Shape.StrokeProperty, "Accent");
        upload.SetResourceReference(Shape.StrokeProperty, "Muted");
        upload.SetResourceReference(Shape.StrokeDashArrayProperty, "UploadDash");
        Children.Add(fill);
        Children.Add(download);
        Children.Add(upload);
        SizeChanged += (_, _) => UpdateChart();
    }

    internal void Update(IReadOnlyCollection<(double Down, double Up)> history)
    {
        samples = history;
        UpdateChart();
    }

    private void UpdateChart()
    {
        double width = Math.Max(1, ActualWidth - 44);
        const double top = 9;
        const double height = 94;
        double peak = Math.Max(1, samples.Select(s => Math.Max(s.Down, s.Up)).DefaultIfEmpty(0).Max());
        double power = Math.Pow(10, Math.Floor(Math.Log10(peak)));
        double scale = (new[] { 1d, 2d, 5d, 10d }.First(m => m * power >= peak)) * power;
        for (int i = 0; i < gridlines.Length; i++)
        {
            double y = top + i * height / 2;
            gridlines[i].X2 = width;
            gridlines[i].Y1 = gridlines[i].Y2 = y;
            labels[i].Text = (scale * (1 - i / 2d)).ToString("0.#", CultureInfo.CurrentCulture);
            SetRight(labels[i], 0);
            SetTop(labels[i], y - 7);
        }

        var down = new PointCollection();
        var up = new PointCollection();
        int index = 30 - samples.Count;
        foreach (var sample in samples)
        {
            double x = index++ * width / 29;
            down.Add(new Point(x, top + height * (1 - sample.Down / scale)));
            up.Add(new Point(x, top + height * (1 - sample.Up / scale)));
        }
        download.Points = down;
        upload.Points = up;
        var area = down.Clone();
        if (area.Count > 0)
        {
            area.Add(new Point(width, top + height));
            area.Add(new Point(area[0].X, top + height));
        }
        fill.Points = area;
    }
}

internal static class DesktopLayout
{
    internal static TextBlock Text(string value, double size = 14, string ink = "Text", bool heading = false)
    {
        var text = new TextBlock { Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (heading)
            text.FontWeight = FontWeights.SemiBold;
        text.SetResourceReference(TextBlock.ForegroundProperty, ink);
        return text;
    }

    internal static Button Button(string label, RoutedEventHandler action, string? style = null)
    {
        var button = new Button { Content = label };
        if (style != null)
            button.SetResourceReference(FrameworkElement.StyleProperty, style);
        button.Click += action;
        return button;
    }

    internal static StackPanel IconLabel(string icon, string label)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        row.Children.Add(new FluentIcon { Glyph = icon, Size = 18, Margin = new Thickness(0, 0, 10, 0) });
        row.Children.Add(new TextBlock { Text = label });
        return row;
    }

    internal static Border Divider(Thickness margin)
    {
        var line = new Border { Height = 1, Margin = margin };
        line.SetResourceReference(Border.BackgroundProperty, "Outline");
        return line;
    }
}

