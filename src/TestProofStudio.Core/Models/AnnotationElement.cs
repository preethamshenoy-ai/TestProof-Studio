namespace TestProofStudio.Core.Models;

public enum AnnotationToolType
{
    Select = 0,
    Arrow = 1,
    Rectangle = 2,
    Ellipse = 3,
    StepBadge = 4,
    Highlight = 5,
    Text = 6,
    Freehand = 7,
    Blur = 8,
    Redact = 9
}

public sealed class AnnotationPoint
{
    public double X { get; set; }
    public double Y { get; set; }
}

public sealed class AnnotationElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public AnnotationToolType ToolType { get; set; }
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    public string ColorHex { get; set; } = "#EF4444";
    public double StrokeThickness { get; set; } = 3.0;
    public double Opacity { get; set; } = 1.0;
    public double FontSize { get; set; } = 18.0;
    public int BlurRadius { get; set; } = 14;
    public string Text { get; set; } = string.Empty;
    public int BadgeNumber { get; set; } = 1;
    public List<AnnotationPoint> Points { get; set; } = [];
}
