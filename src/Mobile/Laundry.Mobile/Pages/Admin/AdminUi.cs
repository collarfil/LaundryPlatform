using Microsoft.Maui.Controls.Shapes;

namespace Laundry.Mobile.Pages.Admin;

/// <summary>Small UI helpers so the platform-admin pages share one look.</summary>
internal static class AdminUi
{
    public static readonly Color Navy = Color.FromArgb("#173B57");
    public static readonly Color Teal = Color.FromArgb("#18A999");
    public static readonly Color Amber = Color.FromArgb("#D99A32");
    public static readonly Color Red = Color.FromArgb("#C0392B");
    public static readonly Color Muted = Color.FromArgb("#5C6F82");
    public static readonly Color Page = Color.FromArgb("#F4F7FA");

    public static Border Card(View content, double padding = 14) => new()
    {
        BackgroundColor = Colors.White,
        Stroke = Color.FromArgb("#E1E8F0"),
        StrokeShape = new RoundRectangle { CornerRadius = 16 },
        Padding = padding,
        Content = content
    };

    public static Label H1(string text = "") => new() { Text = text, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Navy };
    public static Label H2(string text = "") => new() { Text = text, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Navy };
    public static Label Body(string text = "") => new() { Text = text, FontSize = 14, TextColor = Navy };
    public static Label Small(string text = "") => new() { Text = text, FontSize = 12, TextColor = Muted };

    public static Button Primary(string text) => new() { Text = text, BackgroundColor = Teal, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 48 };
    public static Button Secondary(string text) => new() { Text = text, BackgroundColor = Navy, TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 44 };
    public static Button Ghost(string text) => new() { Text = text, BackgroundColor = Color.FromArgb("#E4F6F4"), TextColor = Color.FromArgb("#118578"), FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 44 };
    public static Button Danger(string text) => new() { Text = text, BackgroundColor = Color.FromArgb("#FDECEA"), TextColor = Red, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 44 };

    /// <summary>A KPI tile: caption, big value, optional footnote.</summary>
    public static (Border Tile, Label Value, Label Note) Stat(string caption, Color? valueColor = null)
    {
        var value = new Label { FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = valueColor ?? Navy };
        var note = Small();
        return (Card(new VerticalStackLayout { Children = { Small(caption), value, note } }), value, note);
    }

    /// <summary>A tappable list row with a title, subtitle and optional coloured status line.</summary>
    public static View Row(string title, string subtitle, string? status = null, Color? statusColor = null, Action? onTap = null)
    {
        var stack = new VerticalStackLayout { Spacing = 2 };
        stack.Add(new Label { Text = title, FontSize = 14, FontAttributes = FontAttributes.Bold, TextColor = Navy });
        stack.Add(Small(subtitle));
        if (status is not null)
            stack.Add(new Label { Text = status, FontSize = 13, FontAttributes = FontAttributes.Bold, TextColor = statusColor ?? Teal });
        var card = Card(stack, 12);
        if (onTap is not null)
        {
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) => onTap();
            card.GestureRecognizers.Add(tap);
        }
        return card;
    }

    /// <summary>Standard admin page body: pull-to-refresh around a padded vertical stack.</summary>
    public static (RefreshView Root, VerticalStackLayout Body) Scaffold(Func<Task> refresh)
    {
        var body = new VerticalStackLayout { Padding = 16, Spacing = 12 };
        var refresher = new RefreshView { Content = new ScrollView { Content = body } };
        refresher.Refreshing += async (_, _) =>
        {
            await refresh();
            refresher.IsRefreshing = false;
        };
        return (refresher, body);
    }
}
