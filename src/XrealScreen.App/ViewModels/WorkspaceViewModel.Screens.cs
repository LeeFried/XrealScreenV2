using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XrealScreen.Core.Workspace;

namespace XrealScreen.App.ViewModels;

/// <summary>"Each screen" on the Screens page: resolution per screen, and place, size and distance in a free layout (ADR-0020).</summary>
public sealed partial class WorkspaceViewModel
{
    /// <summary>What the user set, by screen number. Null entries are automatic. Replaced, never changed, so settings compare by reference.</summary>
    private IReadOnlyList<ScreenSetup>? _screenSetups;

    /// <summary>Choices for the resolution box. A running workspace takes a new resolution over at Apply.</summary>
    public IReadOnlyList<string> ResolutionNames { get; } =
        ["Automatic", .. FreeLayout.Resolutions.Select(DescribeResolution)];

    /// <summary>App head tracking with a place of its own for every screen.</summary>
    [ObservableProperty]
    public partial bool FreeLayoutOn { get; set; }

    /// <summary>The free layout is in use: it needs app head tracking.</summary>
    public bool IsFreeLayout => IsAppTracking && FreeLayoutOn;

    public bool IsSharedLayout => !IsFreeLayout;

    /// <summary>The screen shapes of app head tracking, which a free layout replaces by resolutions.</summary>
    public bool ShowTrackingShapes => IsAppTracking && !FreeLayoutOn;

    /// <summary>Raised when a place, size or distance changed, so a running workspace can follow.</summary>
    public event EventHandler? ScreenPlacesChanged;

    partial void OnFreeLayoutOnChanged(bool value)
    {
        NotifyLayoutKind();
        Recompute();
        NotifySelectedScreen();
        if (!_loading)
        {
            HasPendingScreenChanges = true;
        }
    }

    private void NotifyLayoutKind()
    {
        OnPropertyChanged(nameof(IsFreeLayout));
        OnPropertyChanged(nameof(IsSharedLayout));
        OnPropertyChanged(nameof(ShowTrackingShapes));
    }

    private int _selectedScreen = 1;

    /// <summary>Screen the controls edit, from 1. A double so a NumberBox can bind to it.</summary>
    public double SelectedScreen
    {
        get => _selectedScreen;
        set
        {
            int screen = double.IsNaN(value) ? _selectedScreen : (int)Math.Clamp(Math.Round(value), 1, ShownScreenCount);
            if (screen != _selectedScreen)
            {
                _selectedScreen = screen;
                NotifySelectedScreen();
            }
            else if (screen != value)
            {
                OnPropertyChanged(); // an emptied box shows the number again
            }
        }
    }

    public double LastScreenNumber => ShownScreenCount;

    /// <summary>0 = automatic, then <see cref="FreeLayout.Resolutions"/>. -1 for a size from an edited settings file.</summary>
    public int SelectedResolutionIndex
    {
        get => FreeLayout.ChosenResolution(_screenSetups, _selectedScreen - 1) is { } r
            ? FreeLayout.Resolutions.ToList().IndexOf(r) is >= 0 and var index ? index + 1 : -1
            : 0;
        set
        {
            if (value < 0 || value > FreeLayout.Resolutions.Count || value == SelectedResolutionIndex)
            {
                return;
            }

            Resolution? r = value == 0 ? null : FreeLayout.Resolutions[value - 1];
            EditSelected(s => s with { PixelWidth = r?.Width, PixelHeight = r?.Height });
            HasPendingScreenChanges = true;
            RefreshGlassesSignal();
        }
    }

    public double SelectedRight
    {
        get => Selected.RightDegrees!.Value;
        set => EditPlace(value, SelectedRight, v => s => s with { RightDegrees = v });
    }

    public double SelectedUp
    {
        get => Selected.UpDegrees!.Value;
        set => EditPlace(value, SelectedUp, v => s => s with { UpDegrees = v });
    }

    public double SelectedWidth
    {
        get => Selected.WidthMeters!.Value;
        set => EditPlace(value, SelectedWidth, v => s => s with { WidthMeters = v });
    }

    public double SelectedDistance
    {
        get => Selected.DistanceMeters!.Value;
        set => EditPlace(value, SelectedDistance, v => s => s with { DistanceMeters = v });
    }

    public string SelectedRightText => Math.Round(SelectedRight) switch
    {
        0 => "Center",
        > 0 and var d => $"{d:F0}° right",
        var d => $"{-d:F0}° left",
    };

    public string SelectedUpText => Math.Round(SelectedUp) switch
    {
        0 => "Eye level",
        > 0 and var d => $"{d:F0}° up",
        var d => $"{-d:F0}° down",
    };

    public string SelectedWidthText => $"{SelectedWidth:F2} m";

    public string SelectedDistanceText => $"{SelectedDistance:F2} m";

    /// <summary>How much of the view the screen takes and how its pixels map to the glasses.</summary>
    public string SelectedScreenHint
    {
        get
        {
            const double viewDegrees = 45;
            const double pixelsPerDegree = 1920 / viewDegrees;
            if (!IsFreeLayout)
            {
                return "Automatic gives the sharpest text: one desktop pixel per glasses pixel. Another resolution is scaled into this screen's share of the picture.";
            }

            Resolution size = FreeLayout.ChosenResolution(_screenSetups, _selectedScreen - 1) ?? UltrawideModes.Base;
            double degrees = SelectedWidth / SelectedDistance * 180 / Math.PI;
            double detail = size.Width / (degrees * pixelsPerDegree);
            string fit = degrees > viewDegrees ? "wider than the glasses show at once" : "fits in the glasses' view";
            string text = detail switch
            {
                > 1.3 => "It has more pixels than the glasses can show at this size, so small text gets blurry. Make it wider or closer, or lower the resolution.",
                < 0.7 => "It has fewer pixels than the glasses can show at this size, so it looks a little soft.",
                _ => "Its pixels match the glasses well.",
            };
            return $"{degrees:F0}° wide, {fit}. {text}";
        }
    }

    /// <summary>Puts all screens back in the starting layout. Resolutions stay.</summary>
    [RelayCommand]
    private void ResetScreenPlaces()
    {
        if (_screenSetups is not null)
        {
            _screenSetups = [.. _screenSetups.Select(s => new ScreenSetup { PixelWidth = s?.PixelWidth, PixelHeight = s?.PixelHeight })];
        }

        ScreensEdited();
        ScreenPlacesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The settings to save. Null while every screen is automatic.</summary>
    public IReadOnlyList<ScreenSetup>? SavedScreens() => _screenSetups;

    /// <summary>Loads saved settings, or takes over the distances after Ctrl+Alt+Plus/Minus.</summary>
    public void ApplyScreens(IReadOnlyList<ScreenSetup>? screens)
    {
        _screenSetups = screens;
        ScreensEdited();
        if (IsGlassesAnchor)
        {
            RefreshGlassesSignal(); // the split follows the chosen resolutions
        }
    }

    /// <summary>Takes over a move made with the hotkeys. Screens beyond the running ones keep their settings.</summary>
    public void ApplyMovedScreens(IReadOnlyList<ScreenSetup> moved)
    {
        ArgumentNullException.ThrowIfNull(moved);
        var next = Padded(Math.Max(moved.Count, _screenSetups?.Count ?? 0));
        for (int i = 0; i < moved.Count; i++)
        {
            next[i] = next[i] with { DistanceMeters = moved[i].DistanceMeters };
        }

        ApplyScreens(next);
    }

    private ScreenSetup Selected => FreeLayout.Complete(_screenSetups, ShownScreenCount)[Math.Clamp(_selectedScreen, 1, ShownScreenCount) - 1];

    private void EditPlace(double value, double current, Func<float, Func<ScreenSetup, ScreenSetup>> change)
    {
        if (double.IsNaN(value) || Math.Abs(value - current) < 0.0005)
        {
            return;
        }

        EditSelected(change((float)value));
        ScreenPlacesChanged?.Invoke(this, EventArgs.Empty);
    }

    private void EditSelected(Func<ScreenSetup, ScreenSetup> change)
    {
        var next = Padded(Math.Max(_selectedScreen, _screenSetups?.Count ?? 0));
        next[_selectedScreen - 1] = change(next[_selectedScreen - 1]);
        _screenSetups = next;
        ScreensEdited();
    }

    private ScreenSetup[] Padded(int count) =>
        [.. Enumerable.Range(0, count).Select(i => _screenSetups is not null && i < _screenSetups.Count && _screenSetups[i] is { } s ? s : new ScreenSetup())];

    private void ScreensEdited()
    {
        Recompute();
        NotifySelectedScreen();
    }

    /// <summary>The number of screens changed: the selected one may be gone.</summary>
    private void NotifyScreenRange()
    {
        _selectedScreen = Math.Clamp(_selectedScreen, 1, ShownScreenCount);
        OnPropertyChanged(nameof(LastScreenNumber));
        NotifySelectedScreen();
    }

    private void NotifySelectedScreen()
    {
        OnPropertyChanged(nameof(SelectedScreen));
        OnPropertyChanged(nameof(SelectedResolutionIndex));
        OnPropertyChanged(nameof(SelectedRight));
        OnPropertyChanged(nameof(SelectedRightText));
        OnPropertyChanged(nameof(SelectedUp));
        OnPropertyChanged(nameof(SelectedUpText));
        OnPropertyChanged(nameof(SelectedWidth));
        OnPropertyChanged(nameof(SelectedWidthText));
        OnPropertyChanged(nameof(SelectedDistance));
        OnPropertyChanged(nameof(SelectedDistanceText));
        OnPropertyChanged(nameof(SelectedScreenHint));
    }

    /// <summary>Preview and summary of the free layout.</summary>
    private void RecomputeFreeLayout(int count)
    {
        HeadResolutions = FreeLayout.Sizes(_screenSetups, count);
        Placements = FreeLayout.Place(_screenSetups, HeadResolutions);
        double left = Placements.Max(p => p.YawDegrees + HalfWidthDegrees(p));
        double right = Placements.Max(p => HalfWidthDegrees(p) - p.YawDegrees);
        string nod = FreeLayout.NeedsLookingUpOrDown(Placements) ? " · follows looking up and down" : string.Empty;
        Summary = string.Create(CultureInfo.CurrentCulture, $"{count} {(count == 1 ? "screen" : "screens")} placed freely · from {left:F0}° left to {right:F0}° right{nod}");

        static double HalfWidthDegrees(ScreenPlacement p) => p.WidthMeters / p.DistanceMeters * 90 / Math.PI;
    }

    private static string DescribeResolution(Resolution r)
    {
        string shape = r.AspectRatio switch
        {
            < 1 => "portrait",
            < 1.7 => "16:10",
            < 2 => "16:9",
            < 3 => "21:9",
            _ => "32:9",
        };
        return $"{r.Width} × {r.Height} ({shape})";
    }
}
