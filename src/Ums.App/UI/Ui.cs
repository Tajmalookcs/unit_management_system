using Microsoft.Maui.Controls.Shapes;

using Ums.App.Data;

namespace Ums.App.UI;

public record RowData(string Title, string Sub, string Right, string? Badge = null, bool Warn = false)
{
    /// <summary>Page to open when the row is tapped (optional).</summary>
    public Func<Page>? Open { get; init; }

    /// <summary>Small coloured dot before the title (e.g. payment type: cash / udhaar / bank).</summary>
    public Color? Dot { get; init; }

    /// <summary>Badge colours (default: grey chip, or orange when Warn).</summary>
    public Color? BadgeBg { get; init; }
    public Color? BadgeInk { get; init; }
}

/// <summary>
/// A list row without its own card. Rows added one after another are grouped by
/// <c>BasePage.Add</c> into one frosted card with thin lines between them.
/// </summary>
public class ListRow : ContentView
{
    private readonly Border _box;

    public ListRow(View content)
    {
        _box = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            BackgroundColor = Colors.Transparent, // also makes empty space tappable on Windows
            Padding = new Thickness(8, 8),
            Content = content
        };
        Content = _box;
    }

    /// <summary>Marks the row (e.g. the item Enter will add on the Sale screen).</summary>
    public void Highlight(Color bg) => _box.BackgroundColor = bg;
}

/// <summary>
/// Colours, fonts and building blocks so every screen looks the same.
/// Theme: "Spatial UI" (approved 6 Dec 2026, after the daisyUI Spatial UI demo) — grey-blue background with a
/// violet glow, frosted rounded cards, pill top bar, cyan pill buttons, Inter font, Tabler icons.
/// Change colours only here.
/// </summary>
public static class Ui
{
    // ---- Fonts (registered in MauiProgram)
    public const string Font = "Inter";
    public const string FontStrong = "InterSemiBold";
    public const string IconFont = "Tabler";

    // ---- Colours
    public static readonly Color Bg = Color.FromArgb("#D9DFEA");            // page background (grey-blue)
    public static readonly Color Glass = Color.FromRgba(236, 240, 248, 0.92); // frosted cards
    public static readonly Color GlassStroke = Color.FromRgba(255, 255, 255, 0.75);
    public static readonly Color WellBg = Color.FromRgba(255, 255, 255, 0.78);  // input boxes
    public static readonly Color WellStroke = Color.FromArgb("#C7CFDD");
    public static readonly Color Accent = Color.FromArgb("#06B6D4");        // cyan: main buttons, focus
    public static readonly Color OnAccent = Color.FromArgb("#06303A");      // text on cyan
    public static readonly Color AccentSoft = Color.FromArgb("#CFF4FA");    // highlighted row
    public static readonly Color AppBlue = Color.FromArgb("#1E3A8A");       // app mark / logo
    public static readonly Color GlowA = Color.FromArgb("#9C94EC");         // violet glow (centre)
    public static readonly Color GlowB = Color.FromArgb("#B7B0F2");

    // Names kept from earlier themes (used across the pages).
    public static readonly Color Brand = Accent;
    public static readonly Color OnBrand = OnAccent;
    public static readonly Color OnDark = Colors.White;                      // text on dark / red fills
    public static readonly Color PrimarySoft = AccentSoft;
    public static readonly Color BrandSoftBar = GlowB;                       // chart bars
    public static readonly Color Ink = Color.FromArgb("#141A2E");           // main text
    public static readonly Color Muted = Color.FromArgb("#4F5875");         // small / secondary text
    public static readonly Color Placeholder = Color.FromArgb("#8790A8");
    public static readonly Color Surface = Color.FromRgba(255, 255, 255, 0.85);
    public static readonly Color Line = Color.FromArgb("#D3DAE6");          // lines between rows
    public static readonly Color ChipBg = Color.FromArgb("#E2E7F1");
    public static readonly Color ChipInk = Color.FromArgb("#4F5875");
    public static readonly Color WarnBg = Color.FromArgb("#FDE7C8");
    public static readonly Color WarnInk = Color.FromArgb("#8A4B06");
    public static readonly Color Good = Color.FromArgb("#0F7A5C");
    public static readonly Color LogoAccent = Color.FromArgb("#F2B544");
    public static readonly Color Danger = Color.FromArgb("#C62828");
    // Payment dots
    public static readonly Color PayCash = Color.FromArgb("#12A37C");
    public static readonly Color PayUdhaar = Color.FromArgb("#F06A3B");
    public static readonly Color PayBank = Color.FromArgb("#7C5CF6");
    // Side menu
    public static readonly Color Side = Glass;
    public static readonly Color SideLine = Line;
    public static readonly Color SideActive = Colors.White;
    public static readonly Color SideActiveText = Ink;
    public static readonly Color SideTitle = Ink;
    public static readonly Color SideText = Ink;
    public static readonly Color SideHead = Muted;

    // ---- Sizes
    public const double ButtonHeight = 42;
    public const double MenuItemHeight = 38;
    public const double CardRadius = 22;

    // ---- Icons (Tabler Icons, MIT; only the glyphs below are in Resources/Fonts/TablerIcons.ttf)
    public static class Glyph
    {
        public const string Scan = "", Store = "", ChevronRight = "", Back = "", Bell = "",
            Menu = "", Cart = "", Receipt = "", Return = "", Package = "", Stack = "",
            Truck = "", Users = "", UserPlus = "", Badge = "", Wallet = "", Cash = "",
            Bank = "", Coins = "", Notebook = "", Chart = "", UserCog = "倫", Settings = "",
            Licence = "", Cloud = "", Plus = "", Search = "", Minus = "", Up = "",
            Down = "", Logout = "", Key = "", Alert = "", Home = "\ueac1",
            Camera = "\uea54", Barcode = "\uebc6", Bolt = "\uea38", Close = "\ueb55";
    }

    /// <summary>
    /// An icon in a fixed square box, centred both ways, so it never depends on the icon font's line height
    /// (on Android a tall font box pushed icons out of their buttons).
    /// </summary>
    public static Label Icon(string glyph, double size = 18, Color? color = null) => new()
    {
        Text = glyph, FontFamily = IconFont, FontSize = size, TextColor = color ?? Ink,
        WidthRequest = Math.Ceiling(size * 1.3), HeightRequest = Math.Ceiling(size * 1.3),
        HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center,
        HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center,
        LineBreakMode = LineBreakMode.NoWrap
    };

    /// <summary>The soft violet glow behind every screen.</summary>
    public static Brush Glow() => new RadialGradientBrush(new GradientStopCollection
    {
        new GradientStop(GlowA.WithAlpha(0.85f), 0f),
        new GradientStop(GlowB.WithAlpha(0.55f), 0.45f),
        new GradientStop(Bg.WithAlpha(0f), 1f)
    }, new Point(0.5, 0.45), 0.6);

    private static Shadow Halo(float opacity = 0.10f, double radius = 18) => new()
    {
        Brush = new SolidColorBrush(Color.FromRgb(31, 41, 80)),
        Opacity = opacity,
        Offset = new Point(0, 6),
        Radius = (float)radius
    };

    // ---- Text
    public static Label H1(string text) => new() { Text = text, FontFamily = FontStrong, FontSize = 24, TextColor = Ink };
    public static Label H2(string text) => new() { Text = text, FontFamily = FontStrong, FontSize = 16, TextColor = Ink, Margin = new Thickness(2, 8, 0, 0) };
    public static Label Body(string text) => new() { Text = text, FontSize = 14, TextColor = Ink };
    public static Label Small(string text) => new() { Text = text, FontSize = 12, TextColor = Muted };

    // ---- Cards
    public static Border Card(View content, Color? bg = null, double padding = 14) => Card(content, bg, new Thickness(padding));

    /// <summary>A frosted floating card (rounded, soft halo). A colour makes it a solid coloured card.</summary>
    public static Border Card(View content, Color? bg, Thickness padding) => new()
    {
        Stroke = bg == null ? GlassStroke : bg,
        StrokeThickness = 1,
        StrokeShape = new RoundRectangle { CornerRadius = CardRadius },
        BackgroundColor = bg ?? Glass,
        Padding = padding,
        Shadow = Halo(),
        Content = content
    };

    /// <summary>Rows in one frosted card with thin lines between them.</summary>
    public static Border Group(IEnumerable<View> rows)
    {
        var stack = new VerticalStackLayout { Spacing = 0 };
        foreach (var r in rows)
        {
            if (stack.Children.Count > 0) stack.Add(Separator());
            stack.Add(r);
        }
        return Card(stack, null, new Thickness(8, 4));
    }

    public static BoxView Separator() => new() { HeightRequest = 1, Color = Line, Margin = new Thickness(8, 0) };

    // ---- Buttons
    public static Button Primary(string text, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text, BackgroundColor = Accent, TextColor = OnAccent, FontFamily = FontStrong, FontSize = 15,
            CornerRadius = (int)(ButtonHeight / 2), HeightRequest = ButtonHeight, Padding = new Thickness(18, 0),
            Shadow = Halo(0.18f, 12)
        };
        b.Clicked += onClick;
        return b;
    }

    public static Button Secondary(string text, EventHandler onClick)
    {
        var b = new Button
        {
            Text = text, BackgroundColor = Color.FromRgba(255, 255, 255, 0.55), TextColor = Ink, FontFamily = FontStrong, FontSize = 14,
            BorderColor = WellStroke, BorderWidth = 1, CornerRadius = (int)(ButtonHeight / 2), HeightRequest = ButtonHeight,
            Padding = new Thickness(16, 0)
        };
        b.Clicked += onClick;
        return b;
    }

    /// <summary>A short pill button that keeps its own width (e.g. "New sale" on the dashboard).</summary>
    public static Button Pill(string text, EventHandler onClick, bool primary = true)
    {
        var b = primary ? Primary(text, onClick) : Secondary(text, onClick);
        b.HorizontalOptions = LayoutOptions.Start;
        return b;
    }

    // ---- Badges
    public static View Badge(string text, bool warn) => Badge(text, warn ? WarnBg : ChipBg, warn ? WarnInk : ChipInk);

    public static View Badge(string text, Color bg, Color ink) => new Border
    {
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = 10 },
        BackgroundColor = bg,
        Padding = new Thickness(8, 1),
        HorizontalOptions = LayoutOptions.End,
        VerticalOptions = LayoutOptions.Center,
        Content = new Label { Text = text, FontSize = 11, FontFamily = FontStrong, TextColor = ink, MaxLines = 1 }
    };

    public static View Dot(Color color, double size = 8) => new Ellipse
    {
        Fill = new SolidColorBrush(color), WidthRequest = size, HeightRequest = size,
        VerticalOptions = LayoutOptions.Center
    };

    /// <summary>Colour of a sale's payment type (cash green, udhaar coral, bank violet).</summary>
    public static Color PayColor(string paymentKind) => paymentKind switch
    {
        "Udhaar" => PayUdhaar,
        "Account" => PayBank,
        _ => PayCash
    };

    // ---- Rows
    /// <summary>
    /// A compact list row: title + subtitle on the left (one line each, cut with "…"),
    /// amount and optional badge on the right. Desktop: subtitle sits beside the title.
    /// </summary>
    public static ListRow Row(RowData r, Action? onTap = null)
    {
        var title = new Label
        {
            Text = r.Title, FontSize = 14, FontFamily = FontStrong, TextColor = Ink,
            MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center
        };
        Label? sub = string.IsNullOrEmpty(r.Sub) ? null : new Label
        {
            Text = r.Sub, FontSize = 12, TextColor = Muted,
            MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation, VerticalOptions = LayoutOptions.Center
        };

        var right = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center, HorizontalOptions = LayoutOptions.End };
        if (r.Badge != null)
            right.Add(r.BadgeBg != null ? Badge(r.Badge, r.BadgeBg, r.BadgeInk ?? Ink) : Badge(r.Badge, r.Warn));
        if (!string.IsNullOrEmpty(r.Right))
            right.Add(new Label { Text = r.Right, FontSize = 14, FontFamily = FontStrong, TextColor = Ink, MaxLines = 1, VerticalOptions = LayoutOptions.Center });

        var grid = new Grid { ColumnSpacing = 10 };
        int col = 0;
        if (r.Dot != null)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            grid.Add(Dot(r.Dot), col++, 0);
        }
        if (IsDesktop && sub != null)
        {
            // One line on desktop: title | subtitle | amount
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(2, GridUnitType.Star)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(new GridLength(3, GridUnitType.Star)));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            grid.Add(title, col, 0);
            grid.Add(sub, col + 1, 0);
            grid.Add(right, col + 2, 0);
        }
        else
        {
            var left = new VerticalStackLayout { Spacing = 0, VerticalOptions = LayoutOptions.Center };
            left.Add(title);
            if (sub != null) left.Add(sub);
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            grid.Add(left, col, 0);
            grid.Add(right, col + 1, 0);
        }

        var row = new ListRow(grid);
        if (onTap != null)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => onTap();
            row.GestureRecognizers.Add(tap);
        }
        return row;
    }

    // ---- Stats
    /// <summary>A frosted stat card: label, big number, optional trend line ("↗ 38 bills").</summary>
    public static View Stat(string label, string value, string? trend = null, bool down = false)
    {
        var s = new VerticalStackLayout { Spacing = 2 };
        s.Add(new Label { Text = label, FontSize = 12, TextColor = Muted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        s.Add(new Label { Text = value, FontSize = 22, FontFamily = FontStrong, TextColor = Ink, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        if (trend != null)
        {
            s.Add(new Label
            {
                FontSize = 11, TextColor = Muted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation,
                FormattedText = new FormattedString
                {
                    Spans =
                    {
                        new Span { Text = (down ? Glyph.Down : Glyph.Up) + " ", FontFamily = IconFont, FontSize = 12 },
                        new Span { Text = trend }
                    }
                }
            });
        }
        return Card(s, null, new Thickness(14, 12));
    }

    /// <summary>True on the Windows desktop app.</summary>
    public static bool IsDesktop => DeviceInfo.Idiom == DeviceIdiom.Desktop;

    /// <summary>Two-column grid that places children in order.</summary>
    public static Grid TwoCol(params View[] views) => Columns(2, views);

    /// <summary>Stat tiles / quick buttons: 2 per row on phone, 4 per row on desktop.</summary>
    public static Grid Tiles(params View[] views) => Columns(IsDesktop ? 4 : 2, views);

    public static Grid Columns(int cols, View[] views)
    {
        var g = new Grid { ColumnSpacing = 10, RowSpacing = 10 };
        for (int c = 0; c < cols; c++) g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        for (int i = 0; i < views.Length; i++)
        {
            if (g.RowDefinitions.Count <= i / cols) g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            g.Add(views[i], i % cols, i / cols);
        }
        return g;
    }

    // ---- Inputs
    public static Entry Input(string placeholder, Keyboard? keyboard = null) => new()
    {
        Placeholder = placeholder,
        Keyboard = keyboard ?? Keyboard.Text,
        FontSize = 14,
        TextColor = Ink,
        PlaceholderColor = Placeholder,
        BackgroundColor = Colors.Transparent,
        MinimumHeightRequest = 38
    };

    /// <summary>A drop-down list in the theme colours.</summary>
    public static Picker Picker(string title) => new() { Title = title, TextColor = Ink, BackgroundColor = Colors.Transparent, FontSize = 14 };

    /// <summary>Rounded input box (no halo, so long forms stay light).</summary>
    public static Border Well(View input, Color? stroke = null, double strokeWidth = 1) => new()
    {
        Stroke = stroke ?? WellStroke,
        StrokeThickness = strokeWidth,
        StrokeShape = new RoundRectangle { CornerRadius = 14 },
        BackgroundColor = WellBg,
        Padding = new Thickness(10, 0),
        Content = input
    };

    /// <summary>White search pill with a search icon (cyan edge when <paramref name="accent"/>).</summary>
    public static Border SearchBox(Entry entry, bool accent = false, View? trailing = null)
    {
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        row.Add(Icon(Glyph.Search, 18, Muted), 0, 0);
        row.Add(entry, 1, 0);
        if (trailing != null) row.Add(trailing, 2, 0);
        var box = Well(row, accent ? Accent : WellStroke, accent ? 2 : 1);
        box.StrokeShape = new RoundRectangle { CornerRadius = 24 };
        box.Padding = new Thickness(14, 2);
        box.BackgroundColor = Colors.White;
        return box;
    }

    public static View Field(string label, View input)
    {
        var s = new VerticalStackLayout { Spacing = 3 };
        s.Add(new Label { Text = label, FontSize = 12, FontFamily = FontStrong, TextColor = Ink, Margin = new Thickness(4, 0, 0, 0) });
        s.Add(Well(input));
        return s;
    }

    // ---- Logos
    /// <summary>The app mark: blue rounded square with a white file symbol.</summary>
    public static View AppMark(double size) => new Border
    {
        WidthRequest = size, HeightRequest = size,
        StrokeThickness = 0,
        StrokeShape = new RoundRectangle { CornerRadius = size * 0.3 },
        BackgroundColor = AppBlue,
        Content = Icon(Glyph.Notebook, size * 0.55, Colors.White)
    };

    /// <summary>Office badge: rounded square with the office initials (login screen).</summary>
    public static View Logo(double size, bool onDark)
    {
        var inner = new VerticalStackLayout { Spacing = 0, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        inner.Add(new Label
        {
            Text = AppSettings.LogoInitials, FontSize = size * 0.36, FontFamily = FontStrong,
            TextColor = onDark ? AppBlue : Colors.White, HorizontalTextAlignment = TextAlignment.Center
        });
        inner.Add(new BoxView
        {
            HeightRequest = Math.Max(2, size * 0.05), WidthRequest = size * 0.42, CornerRadius = 2,
            Color = LogoAccent, HorizontalOptions = LayoutOptions.Center
        });
        return new Border
        {
            WidthRequest = size, HeightRequest = size,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = size * 0.3 },
            BackgroundColor = onDark ? Colors.White : AppBlue,
            Content = inner
        };
    }
}
