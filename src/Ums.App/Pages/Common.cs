using Ums.App.Data;
using Ums.App.UI;

namespace Ums.App.Pages;

/// <summary>
/// Base for every screen (Spatial UI): grey-blue background with a violet glow, a floating pill top bar,
/// and a scrolling stack of frosted cards. Rebuilt each time it appears. On the PC the side menu floats on the left.
/// </summary>
public abstract class BasePage : ContentPage
{
    protected readonly VerticalStackLayout Stack = new() { Padding = new Thickness(12, 4, 12, 20), Spacing = 10 };

    /// <summary>Widest the content gets on desktop, so lines stay readable.</summary>
    protected virtual double DesktopMaxWidth => 1100;

    /// <summary>Second part of the top bar ("Office › <this>"). Empty = office name only.</summary>
    protected virtual string BarTitle => Title;

    private readonly ContentView _barHost = new();
    private readonly ContentView _sideHost = new();

    protected BasePage(string title)
    {
        Title = title;
        BackgroundColor = Ui.Bg;
        Shell.SetNavBarIsVisible(this, false); // the pill bar replaces the old blue bar

        if (Ui.IsDesktop)
        {
            Stack.Padding = new Thickness(8, 4, 8, 24);
            Stack.MaximumWidthRequest = DesktopMaxWidth;
            Stack.HorizontalOptions = LayoutOptions.Fill;
        }
        var scroll = new ScrollView { Content = Stack };

        // Page area: pill bar on top, scrolling content below, violet glow behind both.
        var area = new Grid
        {
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Star) },
            Background = Ui.Glow()
        };
        _barHost.Margin = Ui.IsDesktop ? new Thickness(0, 14, 14, 10) : new Thickness(10, 8, 10, 8);
        area.Add(_barHost, 0, 0);
        area.Add(scroll, 0, 1);

        if (Ui.IsDesktop)
        {
            // Floating side menu on the left, page on the right.
            var grid = new Grid
            {
                ColumnDefinitions = { new ColumnDefinition(new GridLength(250)), new ColumnDefinition(GridLength.Star) }
            };
            var sideCard = Ui.Card(_sideHost, null, new Thickness(0));
            sideCard.StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 26 };
            sideCard.Margin = new Thickness(14);
            grid.Add(sideCard, 0, 0);
            grid.Add(area, 1, 0);
            Content = grid;
        }
        else
        {
            Content = area;
        }
    }

    /// <summary>Redraws the desktop side menu (active item, shop name, counter mode).</summary>
    public void RefreshSideMenu()
    {
        if (Ui.IsDesktop) _sideHost.Content = AppShell.SideMenu();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Redraw();
    }

    /// <summary>Builds the whole screen again.</summary>
    protected void Redraw()
    {
        try
        {
            RefreshSideMenu();
            _barHost.Content = TopBar();
            ClearPage();
            Build();
        }
        catch (Exception ex)
        {
            // Show the problem on the screen instead of closing the app.
            Log.Error($"Opening {GetType().Name}", ex);
            ClearPage();
            Stack.Add(Ui.H2("Something went wrong on this screen"));
            Stack.Add(Ui.Small(ex.Message));
            Stack.Add(Ui.Small($"Details saved in: {Log.FilePath}"));
        }
    }

    protected abstract void Build();

    // ---- Back (top bar button and the Esc key)
    private bool _goingBack;

    /// <summary>True when Back has somewhere to go: a pushed screen, or a menu screen other than the dashboard.</summary>
    protected bool CanGoBack => Navigation.NavigationStack.Count > 1 || !AppShell.IsHome;

    /// <summary>Goes back one step (the Back button and the Esc key). Forms override it to warn about unsaved changes.</summary>
    public async Task GoBack()
    {
        if (_goingBack) return;
        _goingBack = true;
        try { await OnBack(); }
        catch (Exception ex) { Log.Error($"Back from {GetType().Name}", ex); }
        finally { _goingBack = false; }
    }

    protected virtual Task OnBack() => DefaultBack();

    /// <summary>Pops a pushed screen; on a menu screen opens the dashboard.</summary>
    protected async Task DefaultBack()
    {
        if (Navigation.NavigationStack.Count > 1) await Navigation.PopAsync();
        else if (!AppShell.IsHome && Shell.Current is AppShell shell) await shell.OpenHomeAsync();
    }

#if WINDOWS
    private bool _escAdded;

    /// <summary>On the PC the Esc key works like the Back button.</summary>
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
        if (_escAdded || Handler?.PlatformView is not global::Microsoft.UI.Xaml.UIElement el) return;
        _escAdded = true;
        var esc = new global::Microsoft.UI.Xaml.Input.KeyboardAccelerator { Key = global::Windows.System.VirtualKey.Escape };
        esc.Invoked += async (_, e) =>
        {
            if (Shell.Current?.CurrentPage != this) return; // only the screen on top
            e.Handled = true;
            await GoBack();
        };
        el.KeyboardAccelerators.Add(esc);
        el.KeyboardAcceleratorPlacementMode = global::Microsoft.UI.Xaml.Input.KeyboardAcceleratorPlacementMode.Hidden;
    }
#endif

    // ---- Pill top bar: ← · office › page · user initials
    private View TopBar()
    {
        bool canGoBack = CanGoBack;
        var g = new Grid { ColumnSpacing = 10, Padding = new Thickness(8, 6, 8, 6) };
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        g.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));

        // Left: on the phone the menu button; then "‹ Back" on every screen except the dashboard (Esc does the same on the PC).
        var left = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
        if (!Ui.IsDesktop && Navigation.NavigationStack.Count <= 1)
            left.Add(RoundButton(Ui.Glyph.Menu, () => { Shell.Current.FlyoutIsPresented = true; return Task.CompletedTask; }));
        if (canGoBack) left.Add(BackPill());
        if (left.Count > 0) g.Add(left, 0, 0);

        // Breadcrumb
        var crumb = new HorizontalStackLayout { Spacing = 8, VerticalOptions = LayoutOptions.Center };
        var page = BarTitle;
        bool showOffice = Ui.IsDesktop || string.IsNullOrEmpty(page) || page == AppSettings.OfficeName;
        if (showOffice)
        {
            crumb.Add(Ui.Icon(Ui.Glyph.Home, 17));
            crumb.Add(new Label { Text = AppSettings.OfficeName, FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        }
        if (!string.IsNullOrEmpty(page) && page != AppSettings.OfficeName)
        {
            if (showOffice) crumb.Add(Ui.Icon(Ui.Glyph.ChevronRight, 14, Ui.Muted));
            crumb.Add(new Label { Text = page, FontSize = 14, FontFamily = Ui.IsDesktop ? Ui.Font : Ui.FontStrong, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        }
        g.Add(crumb, 1, 0);

        // User initials (change password / log out)
        var initials = new Border
        {
            WidthRequest = 36, HeightRequest = 36,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
            Stroke = Color.FromArgb("#BCC5D4"), StrokeThickness = 1,
            BackgroundColor = Color.FromArgb("#D3DAE6"),
            Content = new Label { Text = UserInitials, FontFamily = Ui.FontStrong, FontSize = 12, TextColor = Ui.Ink, HorizontalTextAlignment = TextAlignment.Center, VerticalOptions = LayoutOptions.Center }
        };
        Tap(initials, UserMenu);
        g.Add(initials, 3, 0);

        return new Border
        {
            StrokeThickness = 1,
            Stroke = Ui.GlassStroke,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 26 },
            BackgroundColor = Ui.Glass,
            Shadow = new Shadow { Brush = new SolidColorBrush(Color.FromRgb(31, 41, 80)), Opacity = 0.08f, Offset = new Point(0, 4), Radius = 14 },
            Content = g
        };
    }

    private View BackPill()
    {
        var row = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
        row.Add(Ui.Icon(Ui.Glyph.Back, 17));
        row.Add(new Label { Text = "Back", FontSize = 14, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center });
        var b = new Border
        {
            HeightRequest = 36, Padding = new Thickness(10, 0, 14, 0), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 18 },
            BackgroundColor = Color.FromRgba(255, 255, 255, 0.6),
            Content = row
        };
        ToolTipProperties.SetText(b, "Back (Esc)");
        Tap(b, GoBack);
        return b;
    }

    private static View RoundButton(string glyph, Func<Task> onTap)
    {
        var b = new Border
        {
            WidthRequest = 36, HeightRequest = 36, StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.Ellipse(),
            BackgroundColor = Color.FromRgba(255, 255, 255, 0.6),
            Content = Ui.Icon(glyph, 19)
        };
        Tap(b, onTap);
        return b;
    }

    private static void Tap(View v, Func<Task> onTap) => Ui.Clickable(v, onTap, spinner: false);

    private static string UserInitials
    {
        get
        {
            var parts = Auth.CurrentName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var text = parts.Length switch
            {
                0 => "?",
                1 => parts[0][..Math.Min(2, parts[0].Length)],
                _ => $"{parts[0][0]}{parts[^1][0]}"
            };
            return text.ToUpperInvariant();
        }
    }

    private async Task UserMenu()
    {
        var pick = await DisplayActionSheet($"{Auth.CurrentName} · {Auth.Current?.Role}", "Close", null, "Change password", "Log out");
        if (pick == "Change password") await Navigation.PushAsync(AccountForms.ChangePassword());
        else if (pick == "Log out" && await DisplayAlert("Log out", $"Log out {Auth.CurrentName}?", "Log out", "Cancel"))
            LoginPage.LogoutToLogin();
    }

    // ---- Content: rows added one after another share one frosted card.
    private VerticalStackLayout? _openGroup;

    protected void Add(View v)
    {
        if (v is ListRow row)
        {
            if (_openGroup == null)
            {
                _openGroup = new VerticalStackLayout { Spacing = 0 };
                Stack.Add(Ui.Card(_openGroup, null, new Thickness(8, 4)));
            }
            else
            {
                _openGroup.Add(Ui.Separator());
            }
            _openGroup.Add(row);
            return;
        }
        _openGroup = null;
        Stack.Add(v);
    }

    /// <summary>Empties the page (before building it again).</summary>
    protected void ClearPage()
    {
        Stack.Children.Clear();
        _openGroup = null;
    }

    protected Task Go(Page page) => Navigation.PushAsync(page);

    protected Task Info(string message) => DisplayAlert(Title, message, "OK");
}

public record HubOption(string Title, string Description, Func<Page> Make);

/// <summary>A module page that shows its sub-options (e.g. Products → Add Product, Product List…).</summary>
public class HubPage : BasePage
{
    private readonly string _intro;
    private readonly IReadOnlyList<HubOption> _options;
    private readonly Action<HubPage>? _extra;

    public HubPage(string title, string intro, IReadOnlyList<HubOption> options, Action<HubPage>? extra = null) : base(title)
    {
        _intro = intro;
        _options = options;
        _extra = extra;
    }

    public void AddView(View v) => Add(v);

    protected override void Build()
    {
        Add(Ui.H1(Title));
        Add(Ui.Small(_intro));
        foreach (var o in _options)
        {
            var opt = o;
            Add(Ui.Row(new RowData(opt.Title, opt.Description, "›"), () => Go(opt.Make())));
        }
        _extra?.Invoke(this);
    }
}

/// <summary>A simple list with an optional "Add" button at the top.</summary>
public class ListPage : BasePage
{
    private readonly Func<IEnumerable<RowData>> _rows;
    private readonly string? _addText;
    private readonly Func<Page>? _addPage;
    private readonly Func<string>? _summary;

    public ListPage(string title, Func<IEnumerable<RowData>> rows, string? addText = null, Func<Page>? addPage = null, Func<string>? summary = null) : base(title)
    {
        _rows = rows;
        _addText = addText;
        _addPage = addPage;
        _summary = summary;
    }

    protected override void Build()
    {
        Add(Ui.H1(Title));
        if (_summary != null) Add(Ui.Small(_summary()));
        if (_addText != null && _addPage != null)
            Add(Ui.Primary(_addText, async (_, _) => await Go(_addPage())));

        var rows = _rows().ToList();
        if (rows.Count == 0) Add(Ui.Small("Nothing here yet."));
        foreach (var r in rows)
        {
            var open = r.Open;
            Add(Ui.Row(r, open == null ? null : () => Go(open())));
        }
    }
}

/// <summary>A data-entry form. Fields are kept by key; Save calls the handler and goes back.</summary>
public class FormPage : BasePage
{
    private readonly Action<FormPage> _fields;
    private readonly string _saveText;
    private readonly Func<FormPage, string?> _onSave;
    private readonly Dictionary<string, View> _inputs = new();

    private readonly Func<string?>? _onDelete;
    private readonly (string Text, Func<Task> Run)? _extra;

    /// <param name="extra">Optional extra button under Save (e.g. "Open scanned copy").</param>
    public FormPage(string title, Action<FormPage> fields, string saveText, Func<FormPage, string?> onSave, Func<string?>? onDelete = null,
        (string Text, Func<Task> Run)? extra = null) : base(title)
    {
        _fields = fields;
        _saveText = saveText;
        _onSave = onSave;
        _onDelete = onDelete;
        _extra = extra;
    }

    /// <summary>Text box that gets the cursor when the form opens (optional).</summary>
    public string? FocusKey { get; init; }

    /// <summary>True: pressing Enter in any text box saves, like the Save button.</summary>
    public bool EnterSaves { get; init; }

    /// <summary>True: every box is locked and there is no Save or Delete, only Close (e.g. a despatch no. already saved).</summary>
    public bool Locked { get; init; }

    /// <summary>Show a Close button next to Save (default). Close warns first when something was typed or changed.</summary>
    public bool CloseButton { get; init; } = true;

    private string _startState = "";
    private bool _changedByCode;

    /// <summary>Call when a custom field (e.g. a taxpayer box) changed, so Close warns about unsaved changes.</summary>
    public void MarkChanged() => _changedByCode = true;

    /// <summary>All values in the form as one text, to see whether anything changed.</summary>
    private string State()
    {
        var parts = new List<string>();
        foreach (var (k, v) in _inputs.OrderBy(x => x.Key))
        {
            parts.Add(k + "=" + v switch
            {
                Entry e => e.Text ?? "",
                Picker p => p.SelectedIndex.ToString(),
                DatePicker d => ((object?)d.Date)?.ToString() ?? "",
                _ => ""
            });
        }
        foreach (var (k, boxes) in _checks.OrderBy(x => x.Key)) parts.Add(k + "=" + string.Join(",", boxes.Select(b => b.IsChecked)));
        foreach (var (k, f) in _files.OrderBy(x => x.Key)) parts.Add(k + "=" + f);
        return string.Join("\n", parts);
    }

    /// <summary>Back and Esc on a form work like Close: they warn about unsaved changes.</summary>
    protected override Task OnBack() => CloseForm();

    private async Task CloseForm()
    {
        if ((_changedByCode || State() != _startState) &&
            !await DisplayAlert(Title, "You have unsaved changes. Close without saving?", "Close", "Keep editing")) return;
        await DefaultBack();
    }

    /// <summary>Runs after a successful save instead of the "Saved." message and going back (optional).</summary>
    public Func<FormPage, Task>? AfterSave { get; init; }

    /// <param name="trailing">Optional button inside the box on the right (e.g. camera scan for a barcode).</param>
    public void Text(string key, string label, string placeholder = "", Keyboard? keyboard = null, string? value = null, View? trailing = null)
    {
        var e = Ui.Input(placeholder, keyboard);
        if (value != null) e.Text = value;
        if (EnterSaves) e.Completed += async (_, _) => await Save();
        _inputs[key] = e;
        if (trailing == null)
        {
            AddField(key, Ui.Field(label, e));
            return;
        }
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        row.Add(e, 0, 0);
        row.Add(trailing, 1, 0);
        AddField(key, Ui.Field(label, row));
    }

    private readonly Dictionary<string, View> _views = new();

    /// <summary>Adds a field's whole box (label + input) and remembers it by key, so it can be hidden (<see cref="ShowWhen"/>).</summary>
    public void AddField(string key, View view)
    {
        _views[key] = view;
        Add(view);
    }

    /// <summary>
    /// Puts the fields <paramref name="keys"/> (already added, one after another) side by side on one line.
    /// The line hides itself when all its fields are hidden (<see cref="ShowWhen"/>).
    /// </summary>
    public void SameLine(params string[] keys)
    {
        var views = keys.Select(k => _views.TryGetValue(k, out var v) ? v : null).OfType<View>().ToList();
        if (views.Count < 2) return;
        var index = Stack.Children.IndexOf(views[0]);
        if (index < 0) return;
        foreach (var v in views) Stack.Children.Remove(v);
        var line = new Grid { ColumnSpacing = 10 };
        for (int c = 0; c < views.Count; c++)
        {
            // A hidden box gives its room to the others on the line.
            var col = new ColumnDefinition(views[c].IsVisible ? GridLength.Star : new GridLength(0));
            line.ColumnDefinitions.Add(col);
            line.Add(views[c], c, 0);
            var view = views[c];
            view.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(IsVisible)) return;
                col.Width = view.IsVisible ? GridLength.Star : new GridLength(0);
                line.IsVisible = views.Any(x => x.IsVisible);
            };
        }
        line.IsVisible = views.Any(x => x.IsVisible);
        Stack.Children.Insert(index, line);
    }

    /// <summary>Adds any view to the form (e.g. a custom field).</summary>
    public void AddView(View view) => Add(view);

    /// <summary>
    /// Shows the fields <paramref name="keys"/> only while the Choice <paramref name="choiceKey"/> meets <paramref name="when"/>.
    /// Call after those fields are added.
    /// </summary>
    public void ShowWhen(string choiceKey, Func<string, bool> when, params string[] keys)
    {
        if (!_inputs.TryGetValue(choiceKey, out var v) || v is not Picker p) return;
        void Apply()
        {
            var show = when(p.SelectedItem as string ?? "");
            foreach (var k in keys)
                if (_views.TryGetValue(k, out var view)) view.IsVisible = show;
        }
        p.SelectedIndexChanged += (_, _) => Apply();
        Apply();
    }

    /// <summary>Replaces the items of a Choice (e.g. after another field changed).</summary>
    public void SetChoices(string key, IEnumerable<string> items, int selected = 0)
    {
        if (!_inputs.TryGetValue(key, out var v) || v is not Picker p) return;
        p.Items.Clear();
        foreach (var i in items) p.Items.Add(i);
        p.SelectedIndex = p.Items.Count > 0 ? Math.Clamp(selected, 0, p.Items.Count - 1) : -1;
    }

    /// <summary>The text box for a field (to fill it from code, e.g. after a camera scan).</summary>
    public Entry? EntryFor(string key) => _inputs.TryGetValue(key, out var v) ? v as Entry : null;

    public void Number(string key, string label, string placeholder = "0") => Text(key, label, placeholder, Keyboard.Numeric);

    public void Password(string key, string label)
    {
        var e = Ui.Input(label);
        e.IsPassword = true;
        _inputs[key] = e;
        Add(Ui.Field(label, e));
    }

    public void Switch(string key, string label, bool value)
    {
        var p = Ui.Picker(label);
        p.Items.Add("Yes");
        p.Items.Add("No");
        p.SelectedIndex = value ? 0 : 1;
        _inputs[key] = p;
        AddField(key, Ui.Field(label, p));
    }

    public void Choice(string key, string label, IEnumerable<string> items, string? selected) =>
        Choice(key, label, items.ToList(), Math.Max(0, items.ToList().IndexOf(selected ?? "")));

    public void Choice(string key, string label, IEnumerable<string> items, int selected = 0)
    {
        var p = Ui.Picker(label);
        foreach (var i in items) p.Items.Add(i);
        if (p.Items.Count > 0) p.SelectedIndex = Math.Min(selected, p.Items.Count - 1);
        _inputs[key] = p;
        AddField(key, Ui.Field(label, p));
    }

    public void Note(string text) => Add(Ui.Small(text));

    public void Section(string title)
    {
        var h = Ui.H2(title);
        h.Margin = new Thickness(0, 6, 0, 0);
        Add(h);
    }

    public string Get(string key) => _inputs.TryGetValue(key, out var v) switch
    {
        true when v is Entry e => e.Text?.Trim() ?? "",
        true when v is Picker p => p.SelectedItem as string ?? "",
        _ => ""
    };

    /// <summary>Position of the chosen item in a Choice list (-1 if none).</summary>
    public int Index(string key) => _inputs.TryGetValue(key, out var v) && v is Picker p ? p.SelectedIndex : -1;

    /// <summary>True while Save runs again after the user chose "Save anyway" on a warning.</summary>
    public bool Confirmed { get; private set; }

    /// <summary>A date box.</summary>
    private readonly Dictionary<string, string> _dateLabels = new();

    /// <summary>
    /// A date box: type the date day first (18-12-2026, 18/12/26, 181226, 18-12, 18) or pick it with the calendar button.
    /// It is shown as 18-Dec-2026 once the box is left.
    /// </summary>
    public void Date(string key, string label, DateTime? value = null)
    {
        var e = Ui.Input("Day-month-year, e.g. 18-12-2026");
        e.Text = DateText.Show(value ?? DateTime.Today);
        if (EnterSaves) e.Completed += async (_, _) => await Save();
        var calendar = new DatePicker
        {
            Format = " ", WidthRequest = 46, BackgroundColor = Colors.Transparent, TextColor = Ui.Ink,
            Date = value ?? DateTime.Today, VerticalOptions = LayoutOptions.Center
        };
        bool syncing = false;
        calendar.DateSelected += (_, a) =>
        {
            if (syncing) return;
            object? picked = a.NewDate; // works whether the platform's date is nullable or not
            if (picked is DateTime dt) e.Text = DateText.Show(dt);
        };
        e.Unfocused += (_, _) =>
        {
            if (DateText.TryParse(e.Text, out var dt))
            {
                e.Text = DateText.Show(dt);
                syncing = true;
                calendar.Date = dt;
                syncing = false;
            }
        };
        _inputs[key] = e;
        _dateLabels[key] = label;
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 4 };
        row.Add(e, 0, 0);
        row.Add(calendar, 1, 0);
        AddField(key, Ui.Field(label, row));
    }

    /// <summary>The date in a date box. Throws (with the box's name) when what was typed is not a date.</summary>
    public DateTime GetDate(string key)
    {
        if (_inputs.TryGetValue(key, out var v) && v is Entry e)
        {
            if (DateText.TryParse(e.Text, out var dt)) return dt;
            var label = _dateLabels.TryGetValue(key, out var l) ? l : "The date";
            throw new InvalidOperationException($"{label} is not a valid date. Type it day-month-year, e.g. 18-12-2026.");
        }
        return DateTime.Today;
    }

    private readonly Dictionary<string, List<CheckBox>> _checks = new();

    /// <summary>A list of tick-boxes (e.g. the units a user works in). Read back with <see cref="Checked"/>.</summary>
    public void Checks(string key, string label, IReadOnlyList<string> items, ISet<int> ticked)
    {
        var boxes = new List<CheckBox>();
        var stack = new VerticalStackLayout { Spacing = 0 };
        for (int i = 0; i < items.Count; i++)
        {
            var box = new CheckBox { Color = Ui.Brand, IsChecked = ticked.Contains(i), VerticalOptions = LayoutOptions.Center };
            var text = new Label { Text = items[i], FontSize = 14, TextColor = Ui.Ink, VerticalOptions = LayoutOptions.Center };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => box.IsChecked = !box.IsChecked;
            text.GestureRecognizers.Add(tap);
            var row = new HorizontalStackLayout { Spacing = 6 };
            row.Add(box);
            row.Add(text);
            stack.Add(row);
            boxes.Add(box);
        }
        if (items.Count == 0) stack.Add(Ui.Small("Nothing to choose yet."));
        _checks[key] = boxes;
        var s = new VerticalStackLayout { Spacing = 3 };
        s.Add(new Label { Text = label, FontSize = 12, FontFamily = Ui.FontStrong, TextColor = Ui.Ink, Margin = new Thickness(4, 0, 0, 0) });
        s.Add(Ui.Well(stack));
        Add(s);
    }

    /// <summary>Positions of the ticked boxes in a <see cref="Checks"/> list.</summary>
    public List<int> Checked(string key) =>
        _checks.TryGetValue(key, out var boxes) ? Enumerable.Range(0, boxes.Count).Where(i => boxes[i].IsChecked).ToList() : new List<int>();

    private readonly Dictionary<string, string> _files = new();

    /// <summary>
    /// A "choose file" box for a scanned copy (PDF or picture). <paramref name="current"/> is the file already saved, if any.
    /// Read back with <see cref="GetFile"/>: the newly chosen file's full path, or "" to keep the current one.
    /// </summary>
    public void Attach(string key, string label, string? current)
    {
        var shown = new Label
        {
            Text = string.IsNullOrEmpty(current) ? "No file attached" : "A scanned copy is attached",
            FontSize = 13, TextColor = Ui.Muted, VerticalOptions = LayoutOptions.Center,
            MaxLines = 1, LineBreakMode = LineBreakMode.MiddleTruncation
        };
        if (_files.TryGetValue(key, out var picked) && picked.Length > 0) shown.Text = Path.GetFileName(picked);
        var choose = Ui.Pill(string.IsNullOrEmpty(current) ? "Choose file" : "Replace file", async (_, _) =>
        {
            try
            {
                var types = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.WinUI, new[] { ".pdf", ".jpg", ".jpeg", ".png", ".tif", ".tiff", ".bmp" } }
                });
                var result = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = label, FileTypes = types });
                if (result == null) return;
                _files[key] = result.FullPath;
                shown.Text = result.FileName;
                shown.TextColor = Ui.Ink;
            }
            catch (Exception ex)
            {
                await DisplayAlert(Title, $"Could not open the file: {ex.Message}", "OK");
            }
        }, primary: false);
        var row = new Grid { ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Auto) }, ColumnSpacing = 8 };
        row.Add(shown, 0, 0);
        row.Add(choose, 1, 0);
        AddField(key, Ui.Field(label, row));
    }

    /// <summary>Full path of the file chosen in an <see cref="Attach"/> box ("" = nothing new chosen).</summary>
    public string GetFile(string key) => _files.TryGetValue(key, out var v) ? v : "";

    protected override void Build()
    {
        _inputs.Clear();
        _views.Clear();
        _dateLabels.Clear();
        _checks.Clear();
        Add(Ui.H1(Title));
        _fields(this);
        if (Locked)
        {
            foreach (var v in _views.Values) v.IsEnabled = false;
            foreach (var v in _inputs.Values) v.IsEnabled = false;
            Add(Ui.Secondary("Close", async (_, _) => await CloseForm()));
            if (_extra is { } open)
                Add(Ui.Secondary(open.Text, async (_, _) =>
                {
                    try { await open.Run(); }
                    catch (Exception ex) { await DisplayAlert(Title, ex.Message, "OK"); }
                }));
            return;
        }
        var save = Ui.Primary(_saveText, async (_, _) => await Save());
        _saveButton = save;
        if (CloseButton)
        {
            var line = new Grid { ColumnSpacing = 10, ColumnDefinitions = { new ColumnDefinition(GridLength.Star), new ColumnDefinition(GridLength.Star) } };
            line.Add(save, 0, 0);
            line.Add(Ui.Secondary("Close", async (_, _) => await CloseForm()), 1, 0);
            Add(line);
        }
        else Add(save);
        if (_extra is { } extra)
        {
            Add(Ui.Secondary(extra.Text, async (_, _) =>
            {
                try { await extra.Run(); }
                catch (Exception ex) { await DisplayAlert(Title, ex.Message, "OK"); }
            }));
        }
        if (_onDelete != null)
        {
            Add(Ui.Secondary("Delete", async (_, _) =>
            {
                if (!await DisplayAlert(Title, "Delete this record?", "Delete", "Cancel")) return;
                string? error;
                try { error = _onDelete(); }
                catch (Exception ex) { error = ex.Message; }
                if (error != null) { await DisplayAlert(Title, error, "OK"); return; }
                await Navigation.PopAsync();
            }));
        }
    }

    private bool _saving;
    private Button? _saveButton;

    /// <summary>Runs the save check with "Please wait…" on the Save button (also when saved with Enter).</summary>
    private async Task<string?> RunSave()
    {
        string? error = null;
        Exception? thrown = null;
        Task Work()
        {
            try { error = _onSave(this); }
            catch (Exception ex) { thrown = ex; }
            return Task.CompletedTask;
        }
        if (_saveButton is { IsEnabled: true }) await Ui.WhileBusy(_saveButton, Work);
        else await Work();
        if (thrown != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(thrown).Throw();
        return error;
    }

    private async Task Save()
    {
        if (_saving) return;
        _saving = true;
        try
        {
            string? error;
            try { error = await RunSave(); }
            catch (NeedsConfirmation c)
            {
                // e.g. "This CNIC is already used by ...": the user decides whether to save anyway.
                if (!await DisplayAlert(Title, c.Message, "Save anyway", "Cancel")) return;
                Confirmed = true;
                try { error = await RunSave(); }
                catch (Exception ex) { error = ex.Message; }
                finally { Confirmed = false; }
            }
            catch (Exception ex) { error = ex.Message; }
            if (error != null)
            {
                await DisplayAlert(Title, error, "OK");
                return;
            }
            if (AfterSave != null)
            {
                await AfterSave(this);
                return;
            }
            await DisplayAlert(Title, "Saved.", "OK");
            if (Navigation.NavigationStack.Count > 1)
            {
                await Navigation.PopAsync();
            }
            else
            {
                // Root screen (e.g. Returns): clear the form for the next entry.
                ClearPage();
                Build();
            }
        }
        finally { _saving = false; }
    }

    // Keep typed values when the page re-appears (e.g. after a picker dialog).
    private bool _built;
    protected override void OnAppearing()
    {
        if (_built) return;
        _built = true;
        base.OnAppearing();
        _startState = State();
        if (FocusKey != null && EntryFor(FocusKey) is Entry first)
            Dispatcher.DispatchDelayed(TimeSpan.FromMilliseconds(250), () =>
            {
                first.Focus();
                // A suggested value (e.g. the next despatch no.) is selected, so typing replaces it.
                if (!string.IsNullOrEmpty(first.Text))
                {
                    first.CursorPosition = 0;
                    first.SelectionLength = first.Text.Length;
                }
            });
    }
}

/// <summary>Dates and months typed by the user, day first (Pakistan style), and how they are shown.</summary>
public static class DateText
{
    private static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;
    private static readonly string[] MonthNames = { "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" };

    public static string Show(DateTime d) => d.ToString("dd-MMM-yyyy", Inv);
    public static string ShowMonth(DateTime d) => d.ToString("MMM-yyyy", Inv);

    private static string[] Parts(string? text) =>
        (text ?? "").Trim().Split(new[] { '-', '/', '.', ' ', ',' }, StringSplitOptions.RemoveEmptyEntries);

    private static int Month(string s)
    {
        if (int.TryParse(s, out var m)) return m;
        var t = s.ToLowerInvariant();
        return t.Length >= 3 ? Array.IndexOf(MonthNames, t[..3]) + 1 : 0;
    }

    private static int Year(string s) =>
        int.TryParse(s, out var y) ? (s.Length <= 2 ? 2000 + y : y) : 0;

    /// <summary>18-12-2026, 18/12/26, 18.12.2026, 18 Dec 2026, 181226, 18122026, 18-12 (this year), 18 (this month).</summary>
    public static bool TryParse(string? text, out DateTime date)
    {
        date = default;
        var p = Parts(text);
        var today = DateTime.Today;
        int d, m, y;
        if (p.Length == 1 && p[0].All(char.IsDigit))
        {
            var s = p[0];
            if (s.Length <= 2) (d, m, y) = (int.Parse(s), today.Month, today.Year);
            else if (s.Length == 4) (d, m, y) = (int.Parse(s[..2]), int.Parse(s[2..]), today.Year);
            else if (s.Length == 6) (d, m, y) = (int.Parse(s[..2]), int.Parse(s[2..4]), 2000 + int.Parse(s[4..]));
            else if (s.Length == 8) (d, m, y) = (int.Parse(s[..2]), int.Parse(s[2..4]), int.Parse(s[4..]));
            else return false;
        }
        else if (p.Length == 2) (d, m, y) = (int.TryParse(p[0], out var dd) ? dd : 0, Month(p[1]), today.Year);
        else if (p.Length == 3) (d, m, y) = (int.TryParse(p[0], out var dd) ? dd : 0, Month(p[1]), Year(p[2]));
        else return false;
        if (y < 1950 || y > 2100 || m < 1 || m > 12 || d < 1 || d > DateTime.DaysInMonth(y, m)) return false;
        date = new DateTime(y, m, d);
        return true;
    }

    /// <summary>A month and year: 07/2025, 7-2025, 7/25, 072025, 0725, Jul-2025, July 2025. Gives the 1st of that month.</summary>
    public static bool TryParseMonth(string? text, out DateTime month)
    {
        month = default;
        var p = Parts(text);
        int m, y;
        if (p.Length == 1 && p[0].All(char.IsDigit))
        {
            var s = p[0];
            if (s.Length == 6) (m, y) = (int.Parse(s[..2]), int.Parse(s[2..]));
            else if (s.Length == 4) (m, y) = (int.Parse(s[..2]), 2000 + int.Parse(s[2..]));
            else return false;
        }
        else if (p.Length == 1)
        {
            // "Jul2025"
            var s = p[0];
            var letters = new string(s.TakeWhile(char.IsLetter).ToArray());
            (m, y) = (Month(letters), Year(s[letters.Length..]));
        }
        else if (p.Length == 2) (m, y) = (Month(p[0]), Year(p[1]));
        else return false;
        if (y < 1950 || y > 2100 || m < 1 || m > 12) return false;
        month = new DateTime(y, m, 1);
        return true;
    }
}

/// <summary>
/// Thrown by a form's save handler to ask "save anyway?" (e.g. a duplicate CNIC).
/// The form asks the user and, if they agree, runs the handler again with <see cref="FormPage.Confirmed"/> = true.
/// </summary>
public class NeedsConfirmation : Exception
{
    public NeedsConfirmation(string message) : base(message) { }
}
