namespace Laundry.Mobile.Pages;

/// <summary>One input on a <see cref="FormPage"/>.</summary>
public sealed record FormField(
    string Key,
    string Label,
    string? Placeholder = null,
    Keyboard? Keyboard = null,
    string? Initial = null,
    bool IsPassword = false,
    bool Required = true,
    IReadOnlyList<string>? Options = null);

/// <summary>
/// A small modal form. Replaces chains of pop-up prompts: on Android the keyboard often fails to appear
/// for the second and later prompts, and a single screen is easier to fill in anyway.
/// Each field gets the right keyboard (e.g. the phone keypad for phone numbers).
/// </summary>
public sealed class FormPage : ContentPage
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> _result = new();
    private readonly List<(FormField Field, View Input)> _inputs = [];
    private readonly Label _error;
    private Entry? _firstEntry;

    private FormPage(string title, string? subtitle, IReadOnlyList<FormField> fields, string saveText)
    {
        Title = title;
        BackgroundColor = Color.FromArgb("#F4F7FA");

        var stack = new VerticalStackLayout { Padding = new Thickness(20, 24), Spacing = 8 };
        stack.Add(new Label { Text = title, FontSize = 22, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#173B57") });
        if (!string.IsNullOrWhiteSpace(subtitle))
            stack.Add(new Label { Text = subtitle, FontSize = 13, TextColor = Color.FromArgb("#5C6F82") });

        var card = new VerticalStackLayout { Spacing = 6 };
        foreach (var field in fields)
        {
            card.Add(new Label
            {
                Text = field.Required ? field.Label : $"{field.Label} (optional)",
                FontSize = 12,
                TextColor = Color.FromArgb("#5C6F82"),
                Margin = new Thickness(0, 6, 0, 0)
            });

            View input;
            if (field.Options is { Count: > 0 } options)
            {
                var picker = new Picker { ItemsSource = options.ToList(), TextColor = Color.FromArgb("#173B57") };
                picker.SelectedIndex = Math.Max(0, options.ToList().IndexOf(field.Initial ?? options[0]));
                input = picker;
            }
            else
            {
                var entry = new Entry
                {
                    Text = field.Initial ?? string.Empty,
                    Placeholder = field.Placeholder,
                    Keyboard = field.Keyboard ?? Keyboard.Text,
                    IsPassword = field.IsPassword,
                    TextColor = Color.FromArgb("#173B57"),
                    PlaceholderColor = Color.FromArgb("#8A9BAE"),
                    FontSize = 16,
                    ReturnType = ReturnType.Next
                };
                _firstEntry ??= entry;
                input = entry;
            }

            _inputs.Add((field, input));
            card.Add(input);
        }

        // Keyboard "Next" goes to the following box; on the last box the key says "Done" and submits the form.
        // Without this, Android wraps "Next" back to the first box and the keyboard hides the Save button.
        var entries = _inputs.Select(i => i.Input).OfType<Entry>().ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            var next = i + 1 < entries.Count ? entries[i + 1] : null;
            entries[i].ReturnType = next is null ? ReturnType.Done : ReturnType.Next;
            entries[i].Completed += async (_, _) =>
            {
                if (next is not null) next.Focus();
                else await SaveAsync();
            };
        }

        stack.Add(new Border
        {
            BackgroundColor = Colors.White,
            Stroke = Color.FromArgb("#E1E8F0"),
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 16 },
            Padding = 14,
            Content = card
        });

        _error = new Label { TextColor = Color.FromArgb("#C0392B"), FontSize = 13, IsVisible = false };
        stack.Add(_error);

        var save = new Button { Text = saveText, BackgroundColor = Color.FromArgb("#18A999"), TextColor = Colors.White, FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 48 };
        save.Clicked += async (_, _) => await SaveAsync();
        var cancel = new Button { Text = "Cancel", BackgroundColor = Color.FromArgb("#FDECEA"), TextColor = Color.FromArgb("#C0392B"), FontAttributes = FontAttributes.Bold, CornerRadius = 14, HeightRequest = 44 };
        cancel.Clicked += async (_, _) => await CloseAsync(null);
        stack.Add(save);
        stack.Add(cancel);

        Content = new ScrollView { Content = stack };
    }

    /// <summary>Shows the form and returns the values by key, or null if cancelled.</summary>
    public static async Task<IReadOnlyDictionary<string, string>?> ShowAsync(
        string title, IReadOnlyList<FormField> fields, string saveText = "Save", string? subtitle = null)
    {
        var page = new FormPage(title, subtitle, fields, saveText);
        await Shell.Current.Navigation.PushModalAsync(new NavigationPage(page) { BarBackgroundColor = Color.FromArgb("#173B57"), BarTextColor = Colors.White });
        return await page._result.Task;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        // Give the modal time to finish animating, then focus the first field so the keyboard appears.
        await Task.Delay(350);
        _firstEntry?.Focus();
    }

    protected override bool OnBackButtonPressed()
    {
        _ = CloseAsync(null);
        return true;
    }

    private async Task SaveAsync()
    {
        var values = new Dictionary<string, string>();
        foreach (var (field, input) in _inputs)
        {
            var value = input switch
            {
                Entry e => e.Text?.Trim() ?? string.Empty,
                Picker p => p.SelectedItem as string ?? string.Empty,
                _ => string.Empty
            };
            if (field.Required && string.IsNullOrWhiteSpace(value))
            {
                _error.Text = $"{field.Label} is required.";
                _error.IsVisible = true;
                if (input is Entry entry) entry.Focus();
                return;
            }
            values[field.Key] = value;
        }

        await CloseAsync(values);
    }

    private async Task CloseAsync(IReadOnlyDictionary<string, string>? values)
    {
        if (_result.Task.IsCompleted) return;
        foreach (var (_, input) in _inputs)
            if (input is Entry e) e.Unfocus();
        await Shell.Current.Navigation.PopModalAsync();
        _result.TrySetResult(values);
    }
}
