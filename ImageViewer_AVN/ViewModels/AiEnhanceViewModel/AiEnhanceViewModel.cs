using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using ImageViewer_AVN.Commands;
using ImageViewer_AVN.DataModels;
using ImageViewer_AVN.DataModels.AiEnhanceModels;

namespace ImageViewer_AVN.ViewModels.Workspaces.AiEnhanceViewModel;

public class AiEnhanceViewModel : ObservableObject
{
    // ═══════════════════════════════════════════════════
    // CONSTRUCTOR
    // ═══════════════════════════════════════════════════

    public AiEnhanceViewModel()
    {
        // Tab visibility — only one panel visible at a time
        SelectedTabIndex = 0;

        // Defaults
        Sharpness = 72;
        NoiseReduction = 40;
        DetailRecovery = 55;
        Saturation = 60;
        Warmth = 45;
        Contrast = 50;
        StyleBlend = 65;
        LineCrispness = 80;
        DetectionThreshold = 50;
        CreditsRemaining = 48;
        GenerateButtonLabel = "Generate";

        // Style transfer options
        ArtStyles = new ObservableCollection<ArtStyleItem>
        {
            new ArtStyleItem { Name = "Shōjo", Icon = "Heart" },
            new ArtStyleItem { Name = "Shōnen", Icon = "Flash" },
            new ArtStyleItem { Name = "Seinen", Icon = "Moon" },
            new ArtStyleItem { Name = "Watercolor", Icon = "PaintBrush" },
            new ArtStyleItem { Name = "Sketch", Icon = "Edit" },
        };
        SelectedArtStyle = ArtStyles[0];

        // Apply scope options
        ApplyScopeOptions = new ObservableCollection<string>
        {
            "Current page",
            "All pages",
            "Page range...",
        };
        SelectedApplyScope = ApplyScopeOptions[0];

        // Preserve chips — all off by default except the two most common
        PreserveCharacters = true;
        PreserveLineArt = true;
        PreserveBackgrounds = false;
        PreserveText = false;
        PreserveShading = false;

        // Upscale model — Anime4K selected by default
        ModelAnime4K = true;
        ModelESRGAN = false;
        ModelWaifu2x = false;
        ModelESRGANPlus = false;

        // Commands
        CloseCommand = new RelayCommand(_ => RequestClose?.Invoke());
        GenerateCommand = new RelayCommand(_ => ExecuteGenerate(), _ => CanGenerate);
    }


    // ═══════════════════════════════════════════════════
    // EVENTS
    // ═══════════════════════════════════════════════════

    /// <summary>
    /// The Window subscribes to this and calls Close() when it fires.
    /// Keeps the VM free of any Window reference.
    /// </summary>
    public event Action? RequestClose;


    // ═══════════════════════════════════════════════════
    // HEADER
    // ═══════════════════════════════════════════════════

    private string _pageSubtitle = string.Empty;

    public string PageSubtitle
    {
        get => _pageSubtitle;
        set
        {
            if (_pageSubtitle == value) return;
            _pageSubtitle = value;
            OnPropertyChanged(nameof(PageSubtitle));
        }
    }


    // ═══════════════════════════════════════════════════
    // TAB MANAGEMENT
    // ═══════════════════════════════════════════════════

    private int _selectedTabIndex;

    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set
        {
            if (_selectedTabIndex == value) return;
            _selectedTabIndex = value;
            // Notify all tab visibility properties so bindings refresh
            OnPropertyChanged(nameof(IsTab0Visible));
            OnPropertyChanged(nameof(IsTab1Visible));
            OnPropertyChanged(nameof(IsTab2Visible));
            OnPropertyChanged(nameof(IsTab3Visible));
            OnPropertyChanged(nameof(IsTab4Visible));
        }
    }

    // Each tab panel binds its Visibility to one of these
    public Visibility IsTab0Visible => SelectedTabIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsTab1Visible => SelectedTabIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsTab2Visible => SelectedTabIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsTab3Visible => SelectedTabIndex == 3 ? Visibility.Visible : Visibility.Collapsed;
    public Visibility IsTab4Visible => SelectedTabIndex == 4 ? Visibility.Visible : Visibility.Collapsed;


    // ═══════════════════════════════════════════════════
    // TAB 0 — ENHANCE QUALITY
    // ═══════════════════════════════════════════════════

    private string _enhancementMode = "AutoEnhance";

    public string EnhancementMode
    {
        get => _enhancementMode;
        set => SetProperty(ref _enhancementMode, value);
    }

    private double _sharpness;

    public double Sharpness
    {
        get => _sharpness;
        set => SetProperty(ref _sharpness, value);
    }

    private double _noiseReduction;

    public double NoiseReduction
    {
        get => _noiseReduction;
        set => SetProperty(ref _noiseReduction, value);
    }

    private double _detailRecovery;

    public double DetailRecovery
    {
        get => _detailRecovery;
        set => SetProperty(ref _detailRecovery, value);
    }


    // ═══════════════════════════════════════════════════
    // TAB 1 — COLOR
    // ═══════════════════════════════════════════════════

    private string _colorMode = "Colorize";

    public string ColorMode
    {
        get => _colorMode;
        set => SetProperty(ref _colorMode, value);
    }

    private double _saturation;

    public double Saturation
    {
        get => _saturation;
        set => SetProperty(ref _saturation, value);
    }

    private double _warmth;

    public double Warmth
    {
        get => _warmth;
        set => SetProperty(ref _warmth, value);
    }

    private double _contrast;

    public double Contrast
    {
        get => _contrast;
        set => SetProperty(ref _contrast, value);
    }

    // Color palette chips — multi-select, each is independent
    private bool _paletteAnimeVivid = true;

    public bool PaletteAnimeVivid
    {
        get => _paletteAnimeVivid;
        set => SetProperty(ref _paletteAnimeVivid, value);
    }

    private bool _palettePastel;

    public bool PalettePastel
    {
        get => _palettePastel;
        set => SetProperty(ref _palettePastel, value);
    }

    private bool _paletteNoir;

    public bool PaletteNoir
    {
        get => _paletteNoir;
        set => SetProperty(ref _paletteNoir, value);
    }

    private bool _paletteVintage;

    public bool PaletteVintage
    {
        get => _paletteVintage;
        set => SetProperty(ref _paletteVintage, value);
    }

    private bool _paletteNeon;

    public bool PaletteNeon
    {
        get => _paletteNeon;
        set => SetProperty(ref _paletteNeon, value);
    }

    private bool _paletteWatercolor;

    public bool PaletteWatercolor
    {
        get => _paletteWatercolor;
        set => SetProperty(ref _paletteWatercolor, value);
    }


    // ═══════════════════════════════════════════════════
    // TAB 2 — STYLE TRANSFER
    // ═══════════════════════════════════════════════════

    public ObservableCollection<ArtStyleItem> ArtStyles { get; }

    private ArtStyleItem? _selectedArtStyle;

    public ArtStyleItem? SelectedArtStyle
    {
        get => _selectedArtStyle;
        set => SetProperty(ref _selectedArtStyle, value);
    }

    private double _styleBlend;

    public double StyleBlend
    {
        get => _styleBlend;
        set => SetProperty(ref _styleBlend, value);
    }

    // Preserve chips
    private bool _preserveCharacters;

    public bool PreserveCharacters
    {
        get => _preserveCharacters;
        set => SetProperty(ref _preserveCharacters, value);
    }

    private bool _preserveLineArt;

    public bool PreserveLineArt
    {
        get => _preserveLineArt;
        set => SetProperty(ref _preserveLineArt, value);
    }

    private bool _preserveBackgrounds;

    public bool PreserveBackgrounds
    {
        get => _preserveBackgrounds;
        set => SetProperty(ref _preserveBackgrounds, value);
    }

    private bool _preserveText;

    public bool PreserveText
    {
        get => _preserveText;
        set => SetProperty(ref _preserveText, value);
    }

    private bool _preserveShading;

    public bool PreserveShading
    {
        get => _preserveShading;
        set => SetProperty(ref _preserveShading, value);
    }


    // ═══════════════════════════════════════════════════
    // TAB 3 — UPSCALE
    // ═══════════════════════════════════════════════════

    private string _upscaleFactor = "2x";

    public string UpscaleFactor
    {
        get => _upscaleFactor;
        set => SetProperty(ref _upscaleFactor, value);
    }

    // Upscale model chips — single-select enforced in setters
    private bool _modelAnime4K;

    public bool ModelAnime4K
    {
        get => _modelAnime4K;
        set
        {
            if (SetProperty(ref _modelAnime4K, value) && value)
                ClearOtherModels(nameof(ModelAnime4K));
        }
    }

    private bool _modelESRGAN;

    public bool ModelESRGAN
    {
        get => _modelESRGAN;
        set
        {
            if (SetProperty(ref _modelESRGAN, value) && value)
                ClearOtherModels(nameof(ModelESRGAN));
        }
    }

    private bool _modelWaifu2x;

    public bool ModelWaifu2x
    {
        get => _modelWaifu2x;
        set
        {
            if (SetProperty(ref _modelWaifu2x, value) && value)
                ClearOtherModels(nameof(ModelWaifu2x));
        }
    }

    private bool _modelESRGANPlus;

    public bool ModelESRGANPlus
    {
        get => _modelESRGANPlus;
        set
        {
            if (SetProperty(ref _modelESRGANPlus, value) && value)
                ClearOtherModels(nameof(ModelESRGANPlus));
        }
    }

    /// <summary>
    /// Deselects all model chips except the one that was just set to true,
    /// without re-triggering each other's setters via a guard flag.
    /// </summary>
    private bool _clearingModels;

    private void ClearOtherModels(string activeProperty)
    {
        if (_clearingModels) return;
        _clearingModels = true;

        if (activeProperty != nameof(ModelAnime4K)) ModelAnime4K = false;
        if (activeProperty != nameof(ModelESRGAN)) ModelESRGAN = false;
        if (activeProperty != nameof(ModelWaifu2x)) ModelWaifu2x = false;
        if (activeProperty != nameof(ModelESRGANPlus)) ModelESRGANPlus = false;

        _clearingModels = false;
    }

    private double _lineCrispness;

    public double LineCrispness
    {
        get => _lineCrispness;
        set => SetProperty(ref _lineCrispness, value);
    }


    // ═══════════════════════════════════════════════════
    // TAB 4 — RESTORE
    // ═══════════════════════════════════════════════════

    private string _restorationType = "Inpaint";

    public string RestorationType
    {
        get => _restorationType;
        set => SetProperty(ref _restorationType, value);
    }

    private double _detectionThreshold;

    public double DetectionThreshold
    {
        get => _detectionThreshold;
        set => SetProperty(ref _detectionThreshold, value);
    }


    // ═══════════════════════════════════════════════════
    // FOOTER
    // ═══════════════════════════════════════════════════

    public ObservableCollection<string> ApplyScopeOptions { get; }

    private string _selectedApplyScope = string.Empty;

    public string SelectedApplyScope
    {
        get => _selectedApplyScope;
        set => SetProperty(ref _selectedApplyScope, value);
    }

    private int _creditsRemaining;

    public int CreditsRemaining
    {
        get => _creditsRemaining;
        set => SetProperty(ref _creditsRemaining, value);
    }


    // ═══════════════════════════════════════════════════
    // GENERATE STATE
    // ═══════════════════════════════════════════════════

    private bool _isGenerating;

    public bool IsGenerating
    {
        get => _isGenerating;
        set
        {
            if (!SetProperty(ref _isGenerating, value)) return;
            OnPropertyChanged(nameof(CanGenerate));
            OnPropertyChanged(nameof(GenerateButtonLabel));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool CanGenerate => !IsGenerating && CreditsRemaining > 0;

    private string _generateButtonLabel = string.Empty;

    public string GenerateButtonLabel
    {
        get => _generateButtonLabel;
        set => SetProperty(ref _generateButtonLabel, value);
    }

    private async void ExecuteGenerate()
    {
        IsGenerating = true;
        GenerateButtonLabel = "Generating...";

        try
        {
            // Build the request from current VM state
            var request = BuildEnhanceRequest();

            // Hand off to your AI service layer
            // await AiEnhanceService.RunAsync(request);

            GenerateButtonLabel = "Done ✓";
            await Task.Delay(1800);
            RequestClose?.Invoke();
        }
        catch (Exception ex)
        {
            GenerateButtonLabel = "Error — retry";
            // Log or surface ex as needed
            _ = ex;
        }
        finally
        {
            IsGenerating = false;
            GenerateButtonLabel = "Generate";
        }
    }

    private AiEnhanceRequest BuildEnhanceRequest()
    {
        return new AiEnhanceRequest
        {
            Tab = SelectedTabIndex,
            // Tab 0
            EnhancementMode = EnhancementMode,
            Sharpness = Sharpness / 100.0,
            NoiseReduction = NoiseReduction / 100.0,
            DetailRecovery = DetailRecovery / 100.0,
            // Tab 1
            ColorMode = ColorMode,
            Saturation = Saturation / 100.0,
            Warmth = Warmth / 100.0,
            Contrast = Contrast / 100.0,
            ColorPalettes = GetSelectedPalettes(),
            // Tab 2
            ArtStyle = SelectedArtStyle?.Name ?? string.Empty,
            StyleBlend = StyleBlend / 100.0,
            PreserveFlags = GetPreserveFlags(),
            // Tab 3
            UpscaleFactor = UpscaleFactor,
            UpscaleModel = GetSelectedModel(),
            LineCrispness = LineCrispness / 100.0,
            // Tab 4
            RestorationType = RestorationType,
            DetectionThreshold = DetectionThreshold / 100.0,
            // Footer
            ApplyScope = SelectedApplyScope,
        };
    }

    private List<string> GetSelectedPalettes()
    {
        var result = new List<string>();
        if (PaletteAnimeVivid) result.Add("AnimeVivid");
        if (PalettePastel) result.Add("Pastel");
        if (PaletteNoir) result.Add("Noir");
        if (PaletteVintage) result.Add("Vintage");
        if (PaletteNeon) result.Add("Neon");
        if (PaletteWatercolor) result.Add("Watercolor");
        return result;
    }

    private List<string> GetPreserveFlags()
    {
        var result = new List<string>();
        if (PreserveCharacters) result.Add("Characters");
        if (PreserveLineArt) result.Add("LineArt");
        if (PreserveBackgrounds) result.Add("Backgrounds");
        if (PreserveText) result.Add("Text");
        if (PreserveShading) result.Add("Shading");
        return result;
    }

    private string GetSelectedModel()
    {
        if (ModelAnime4K) return "Anime4K";
        if (ModelESRGAN) return "RealESRGAN";
        if (ModelWaifu2x) return "Waifu2x";
        if (ModelESRGANPlus) return "ESRGAN+";
        return "Anime4K";
    }


    // ═══════════════════════════════════════════════════
    // COMMANDS
    // ═══════════════════════════════════════════════════

    public ICommand CloseCommand { get; set; }
    public ICommand GenerateCommand { get; }
}