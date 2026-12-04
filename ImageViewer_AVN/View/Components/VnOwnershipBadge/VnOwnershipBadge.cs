using System.Windows;
using System.Windows.Controls;
using ImageViewer_AVN.DataModels.Library;
using ImageViewer_AVN.Services.Library;
using Microsoft.Extensions.DependencyInjection;

namespace ImageViewer_AVN.View.Components.VnOwnershipBadge;

/// <summary>
/// The ownership badge every visual novel card shows: visible when the visual novel is in the library (a local visual
/// novel in the sync directory, or installed on Steam), hidden otherwise. The tooltip says where ("In library: Read
/// Later", "Installed on Steam, in: Favorites"). Bind any of the ids the card knows; the badge asks
/// <see cref="IVnOwnershipService"/> and updates live while it is on screen.
/// </summary>
/// <example><c>&lt;badge:VnOwnershipBadge VndbId="{Binding VndbId}" SteamAppId="{Binding SteamAppId}" /&gt;</c></example>
public class VnOwnershipBadge : Control
{
    static VnOwnershipBadge()
    {
        DefaultStyleKeyProperty.OverrideMetadata(typeof(VnOwnershipBadge), new FrameworkPropertyMetadata(typeof(VnOwnershipBadge)));
    }

    public VnOwnershipBadge()
    {
        SetCurrentValue(VisibilityProperty, Visibility.Collapsed); // until we know it's owned
        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    // ---- ids (bind whichever the card has)

    public static readonly DependencyProperty VndbIdProperty = DependencyProperty.Register(
        nameof(VndbId), typeof(string), typeof(VnOwnershipBadge), new PropertyMetadata(null, OnIdChanged));

    /// <summary>VNDB id, e.g. "v17".</summary>
    public string? VndbId
    {
        get => (string?)GetValue(VndbIdProperty);
        set => SetValue(VndbIdProperty, value);
    }

    public static readonly DependencyProperty SteamAppIdProperty = DependencyProperty.Register(
        nameof(SteamAppId), typeof(long?), typeof(VnOwnershipBadge), new PropertyMetadata(null, OnIdChanged));

    public long? SteamAppId
    {
        get => (long?)GetValue(SteamAppIdProperty);
        set => SetValue(SteamAppIdProperty, value);
    }

    public static readonly DependencyProperty F95ThreadIdProperty = DependencyProperty.Register(
        nameof(F95ThreadId), typeof(long?), typeof(VnOwnershipBadge), new PropertyMetadata(null, OnIdChanged));

    public long? F95ThreadId
    {
        get => (long?)GetValue(F95ThreadIdProperty);
        set => SetValue(F95ThreadIdProperty, value);
    }

    public static readonly DependencyProperty ItchUrlProperty = DependencyProperty.Register(
        nameof(ItchUrl), typeof(string), typeof(VnOwnershipBadge), new PropertyMetadata(null, OnIdChanged));

    public string? ItchUrl
    {
        get => (string?)GetValue(ItchUrlProperty);
        set => SetValue(ItchUrlProperty, value);
    }

    /// <summary>A library key ("v17", "steam:…", "local:…") instead of separate ids.</summary>
    public static readonly DependencyProperty VnKeyProperty = DependencyProperty.Register(
        nameof(VnKey), typeof(string), typeof(VnOwnershipBadge), new PropertyMetadata(null, OnIdChanged));

    public string? VnKey
    {
        get => (string?)GetValue(VnKeyProperty);
        set => SetValue(VnKeyProperty, value);
    }

    /// <summary>Icon only (list rows, tight spots); the tooltip still says where.</summary>
    public static readonly DependencyProperty IsCompactProperty = DependencyProperty.Register(
        nameof(IsCompact), typeof(bool), typeof(VnOwnershipBadge), new PropertyMetadata(false));

    public bool IsCompact
    {
        get => (bool)GetValue(IsCompactProperty);
        set => SetValue(IsCompactProperty, value);
    }

    /// <summary>The service to ask; defaults to the app's. Set it in tests or design views.</summary>
    public IVnOwnershipService? OwnershipService { get; set; }

    // ---- result (read-only, for the template and for triggers on the card)

    private static readonly DependencyPropertyKey OwnershipPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(Ownership), typeof(VnOwnership), typeof(VnOwnershipBadge), new PropertyMetadata(VnOwnership.None));

    public static readonly DependencyProperty OwnershipProperty = OwnershipPropertyKey.DependencyProperty;

    public VnOwnership Ownership => (VnOwnership)GetValue(OwnershipProperty);

    private static readonly DependencyPropertyKey LabelPropertyKey = DependencyProperty.RegisterReadOnly(
        nameof(Label), typeof(string), typeof(VnOwnershipBadge), new PropertyMetadata(""));

    public static readonly DependencyProperty LabelProperty = LabelPropertyKey.DependencyProperty;

    /// <summary>"IN LIBRARY" or "ON STEAM".</summary>
    public string Label => (string)GetValue(LabelProperty);

    // ---- wiring

    private IVnOwnershipService? _attached;

    private IVnOwnershipService? Service =>
        OwnershipService ?? View.App.ServiceProvider?.GetService<IVnOwnershipService>();

    private void Attach()
    {
        Detach();
        _attached = Service;
        if (_attached != null) _attached.Changed += OnOwnershipChanged;
        Update();
    }

    private void Detach()
    {
        if (_attached != null) _attached.Changed -= OnOwnershipChanged;
        _attached = null;
    }

    private void OnOwnershipChanged(object? sender, EventArgs e)
    {
        if (Dispatcher.CheckAccess()) Update();
        else Dispatcher.BeginInvoke(Update);
    }

    private static void OnIdChanged(DependencyObject d, DependencyPropertyChangedEventArgs e) => ((VnOwnershipBadge)d).Update();

    private void Update()
    {
        var service = _attached ?? Service;
        var ownership = VnOwnership.None;
        if (service != null)
        {
            ownership = !string.IsNullOrWhiteSpace(VnKey)
                ? service.GetOwnership(DataModels.Library.VnKey.FromStored(VnKey.Trim()))
                : service.GetOwnership(new VnSourceIds { Vndb = VndbId, Steam = SteamAppId, F95 = F95ThreadId, Itch = ItchUrl });
        }

        SetValue(OwnershipPropertyKey, ownership);
        SetValue(LabelPropertyKey, ownership.HasLocalCopy ? "IN LIBRARY" : ownership.IsInstalledOnSteam ? "ON STEAM" : "");
        ToolTip = ownership.IsOwned ? ownership.Description : null;
        SetCurrentValue(VisibilityProperty, ownership.IsOwned ? Visibility.Visible : Visibility.Collapsed);
        System.Windows.Automation.AutomationProperties.SetName(this, ownership.IsOwned ? ownership.Description : "");
    }
}
