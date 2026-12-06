using cDiskChart.ViewModels;

namespace cDiskChart.Tests.ViewModels;

public sealed class AboutDocumentTests
{
    private const string Title = "Notices";

    [Fact]
    public void Parse_KeepsTheTitle()
    {
        var document = AboutDocument.Parse(Title, "Text");

        Assert.Equal(Title, document.Title);
    }

    [Fact]
    public void Parse_JoinsHardWrappedLinesIntoOneParagraph()
    {
        var document = AboutDocument.Parse(Title, "Permission is hereby granted,\nfree of charge,\r\n   to any person.");

        var block = Assert.Single(document.Blocks);
        Assert.Equal(new AboutDocumentBlock(AboutDocumentBlockKind.Paragraph, "Permission is hereby granted, free of charge, to any person."), block);
    }

    [Fact]
    public void Parse_SplitsParagraphsAtBlankLines()
    {
        var document = AboutDocument.Parse(Title, "MIT License\n\nCopyright (c) Someone\n \n\nThe above notice.\n");

        Assert.Equal(new[] { "MIT License", "Copyright (c) Someone", "The above notice." }, document.Blocks.Select(block => block.Text));
        Assert.All(document.Blocks, block => Assert.Equal(AboutDocumentBlockKind.Paragraph, block.Kind));
    }

    [Fact]
    public void Parse_ReadsHeadingsBySizeAndKeepsUnspacedHashesAsText()
    {
        var document = AboutDocument.Parse(Title, "## Part\n### Component\nBody\n#1 is text");

        Assert.Equal(
            new[]
            {
                new AboutDocumentBlock(AboutDocumentBlockKind.Heading, "Part"),
                new AboutDocumentBlock(AboutDocumentBlockKind.Subheading, "Component"),
                new AboutDocumentBlock(AboutDocumentBlockKind.Paragraph, "Body #1 is text"),
            },
            document.Blocks);
    }

    [Fact]
    public void Parse_ReadsListItemsAndTheirContinuationLines()
    {
        var document = AboutDocument.Parse(Title, "Intro\n- License: MIT\n- Source: a long\n  wrapped line\n\nAfter");

        Assert.Equal(
            new[]
            {
                new AboutDocumentBlock(AboutDocumentBlockKind.Paragraph, "Intro"),
                new AboutDocumentBlock(AboutDocumentBlockKind.ListItem, "License: MIT"),
                new AboutDocumentBlock(AboutDocumentBlockKind.ListItem, "Source: a long wrapped line"),
                new AboutDocumentBlock(AboutDocumentBlockKind.Paragraph, "After"),
            },
            document.Blocks);
    }

    [Fact]
    public void Parse_OfBlankText_HasNoBlocks()
    {
        var document = AboutDocument.Parse(Title, "\n \r\n");

        Assert.Empty(document.Blocks);
    }
}
