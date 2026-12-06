namespace cDiskChart.ViewModels;

/// <summary>One styled run of a legal text, already unwrapped so the dialog can reflow it to its own width.</summary>
public sealed record AboutDocumentBlock(AboutDocumentBlockKind Kind, string Text);
