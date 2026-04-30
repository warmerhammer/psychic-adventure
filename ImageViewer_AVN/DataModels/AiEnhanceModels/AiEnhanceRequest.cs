namespace ImageViewer_AVN.DataModels.AiEnhanceModels;

public class AiEnhanceRequest
{
    public int Tab { get; set; }
    public string EnhancementMode { get; set; } = string.Empty;
    public double Sharpness { get; set; }
    public double NoiseReduction { get; set; }
    public double DetailRecovery { get; set; }
    public string ColorMode { get; set; } = string.Empty;
    public double Saturation { get; set; }
    public double Warmth { get; set; }
    public double Contrast { get; set; }
    public List<string> ColorPalettes { get; set; } = [];
    public string ArtStyle { get; set; } = string.Empty;
    public double StyleBlend { get; set; }
    public List<string> PreserveFlags { get; set; } = [];
    public string UpscaleFactor { get; set; } = string.Empty;
    public string UpscaleModel { get; set; } = string.Empty;
    public double LineCrispness { get; set; }
    public string RestorationType { get; set; } = string.Empty;
    public double DetectionThreshold { get; set; }
    public string ApplyScope { get; set; } = string.Empty;
}