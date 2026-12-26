using DesktopIsland.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using System.Xml.Linq;

namespace DesktopIsland.UI;

/// <summary>
/// Иконка расширения из SVG (только элементы path, без transform), красится цветом текста.
/// Нет файла или он не разобрался: глиф. Размер задаётся через Width и Height.
/// </summary>
public sealed partial class ExtensionIcon : UserControl
{
    public static readonly DependencyProperty IconPathProperty = DependencyProperty.Register(
        nameof(IconPath), typeof(string), typeof(ExtensionIcon), new PropertyMetadata(null, OnChanged));

    public static readonly DependencyProperty GlyphProperty = DependencyProperty.Register(
        nameof(Glyph), typeof(string), typeof(ExtensionIcon), new PropertyMetadata(null, OnChanged));

    public ExtensionIcon()
    {
        IsTabStop = false;
        Loaded += (_, _) => Build();
    }

    /// <summary>Путь относительно папки приложения, например Extensions/Docker/Assets/icon.svg.</summary>
    public string? IconPath
    {
        get => (string?)GetValue(IconPathProperty);
        set => SetValue(IconPathProperty, value);
    }

    public string? Glyph
    {
        get => (string?)GetValue(GlyphProperty);
        set => SetValue(GlyphProperty, value);
    }

    private static void OnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) =>
        ((ExtensionIcon)d).Build();

    private void Build()
    {
        double size = double.IsNaN(Height) ? 20 : Height;

        Content = LoadGeometry(IconPath) is { } data
            ? new Viewbox { Width = size, Height = size, Child = new PathIcon { Data = data } }
            : new FontIcon { Glyph = Glyph ?? "", FontSize = size };
    }

    // Geometry нельзя разделять между элементами, поэтому разбираем на каждый вызов
    private static Geometry? LoadGeometry(string? relativePath)
    {
        if (string.IsNullOrEmpty(relativePath))
            return null;

        string file = Path.Combine(AppContext.BaseDirectory, relativePath);

        if (!File.Exists(file))
            return null;

        try
        {
            var group = new GeometryGroup { FillRule = FillRule.Nonzero };

            foreach (var path in XDocument.Load(file).Descendants().Where(e => e.Name.LocalName == "path"))
            {
                if (path.Attribute("d")?.Value is { } d)
                    group.Children.Add((Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), "F1 " + d));
            }

            return group.Children.Count > 0 ? group : null;
        }
        catch (Exception ex)
        {
            AppLog.Warn($"Icon load failed: {relativePath}", ex, throttleKey: $"icon:{relativePath}");
            return null;
        }
    }
}
