using Markdig;
using Markdig.Extensions.AutoLinks;
using Markdig.Extensions.TaskLists;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Desktop_Frames.Localization;
using DocumentInline = System.Windows.Documents.Inline;
using DocumentList = System.Windows.Documents.List;

namespace Desktop_Frames;

internal static class NoteMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseTaskLists()
        .UseAutoLinks(new AutoLinkOptions { UseHttpsForWWWLinks = true }).Build();
    private static readonly FontFamily CodeFont = new("Consolas");

    internal static FlowDocument Render(TextBox editor, (Brush Fill, Brush Ink, Brush Rule) palette)
    {
        var document = new FlowDocument { PagePadding = editor.Padding };
        document.SetBinding(TextElement.FontFamilyProperty, new Binding(nameof(editor.FontFamily)) { Source = editor });
        document.SetBinding(TextElement.FontSizeProperty, new Binding(nameof(editor.FontSize)) { Source = editor });
        document.SetBinding(TextElement.ForegroundProperty, new Binding(nameof(editor.Foreground)) { Source = editor });
        var linkStyle = new Style(typeof(Hyperlink));
        linkStyle.Setters.Add(new Setter(TextElement.ForegroundProperty, new Binding(nameof(editor.Foreground)) { Source = editor }));
        linkStyle.Setters.Add(new Setter(TextElement.FontWeightProperty, FontWeights.SemiBold));
        document.Resources[typeof(Hyperlink)] = linkStyle;
        document.AddHandler(Hyperlink.RequestNavigateEvent, new RequestNavigateEventHandler(OpenWebLink));
        foreach (var block in Markdown.Parse(editor.Text, Pipeline))
            AddBlock(document.Blocks, block, editor.FontSize, palette);
        return document;
    }

    private static void AddBlock(BlockCollection target, Markdig.Syntax.Block block, double fontSize,
        (Brush Fill, Brush Ink, Brush Rule) palette)
    {
        switch (block)
        {
            // Markdig parses adjacent dashes as a level-two heading. Notes reserve
            // three or more dashes for a divider, even directly after a paragraph.
            case HeadingBlock { IsSetext: true, Level: 2, HeaderCharCount: >= 3 } divider:
                AddParagraph(target, divider.Inline, fontSize, (palette.Fill, palette.Ink));
                AddRule(target, palette.Rule);
                break;
            case HeadingBlock heading:
                var title = new Paragraph
                {
                    FontWeight = FontWeights.Bold,
                    FontSize = fontSize * Math.Max(1, 1.65 - heading.Level * .12),
                    Margin = new Thickness(0, 0, 0, 6)
                };
                AddInlines(title.Inlines, heading.Inline, title.FontSize, (palette.Fill, palette.Ink));
                target.Add(title);
                break;
            case ParagraphBlock paragraph:
                AddParagraph(target, paragraph.Inline, fontSize, (palette.Fill, palette.Ink));
                break;
            case ListBlock list:
                var numbered = list.IsOrdered;
                bool checklist = !numbered && list.All(child =>
                    child is ListItemBlock item && item.FirstOrDefault() is ParagraphBlock { Inline.FirstChild: TaskList });
                var items = new DocumentList
                {
                    MarkerStyle = numbered ? TextMarkerStyle.Decimal : checklist ? TextMarkerStyle.None : TextMarkerStyle.Disc,
                    Padding = new Thickness(checklist ? 0 : 20, 0, 0, 0),
                    Margin = new Thickness(0, 0, 0, 5)
                };
                if (numbered && int.TryParse(list.OrderedStart, out int start) && start > 0) items.StartIndex = start;
                foreach (var child in list)
                {
                    if (child is not ListItemBlock item) continue;
                    var row = new ListItem();
                    foreach (var content in item) AddBlock(row.Blocks, content, fontSize, palette);
                    items.ListItems.Add(row);
                }
                target.Add(items);
                break;
            case CodeBlock code:
                target.Add(new Paragraph(new Run(code.Lines.ToString()))
                {
                    FontFamily = CodeFont, FontSize = CodeSize(fontSize), FontStyle = FontStyles.Normal,
                    Background = palette.Fill, Foreground = palette.Ink, BorderBrush = palette.Rule,
                    BorderThickness = new Thickness(2, 0, 0, 0), Padding = new Thickness(7, 4, 6, 4),
                    Margin = new Thickness(0, 1, 0, 7)
                });
                break;
            case QuoteBlock quote:
                var section = new Section { Margin = new Thickness(12, 0, 0, 4), FontStyle = FontStyles.Italic };
                foreach (var child in quote) AddBlock(section.Blocks, child, fontSize, palette);
                target.Add(section);
                break;
            case ThematicBreakBlock:
                AddRule(target, palette.Rule);
                break;
        }
    }

    private static void AddParagraph(BlockCollection target, ContainerInline? source, double fontSize, (Brush Fill, Brush Ink) inlineCode)
    {
        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 5) };
        AddInlines(paragraph.Inlines, source, fontSize, inlineCode);
        target.Add(paragraph);
    }

    private static void AddRule(BlockCollection target, Brush brush)
    {
        target.Add(new BlockUIContainer(new Border
        {
            Background = brush, Height = 1, HorizontalAlignment = HorizontalAlignment.Stretch,
            IsHitTestVisible = false, Margin = new Thickness(0, 4, 0, 7)
        }));
    }

    private static double CodeSize(double fontSize) => Math.Max(Math.Min(11, fontSize), fontSize * 0.94);

    private static void AddInlines(InlineCollection target, ContainerInline? source,
        double fontSize, (Brush Fill, Brush Ink) inlineCode, bool allowLinks = true)
    {
        if (source == null) return;
        foreach (var inline in source)
        {
            if (inline is LinkInline link)
            {
                // Alt text and unsupported links stay readable, including nested formatting.
                Span label = allowLinks && !link.IsImage && WebUri(link.Url) is { } uri ? CreateLink(uri) : new Span();
                AddInlines(label.Inlines, link, fontSize, inlineCode, allowLinks: false);
                target.Add(label);
                continue;
            }
            DocumentInline? output = inline switch
            {
                LiteralInline text => new Run(text.Content.ToString()),
                CodeInline code => new Run(code.Content)
                {
                    FontFamily = CodeFont,
                    FontSize = CodeSize(fontSize),
                    FontStyle = FontStyles.Normal,
                    FontWeight = FontWeights.SemiBold,
                    Background = inlineCode.Fill,
                    Foreground = inlineCode.Ink
                },
                LineBreakInline => new LineBreak(),
                TaskList task => new Run(task.Checked ? "☑" : "☐"),
                AutolinkInline auto => RenderAutolink(auto, allowLinks),
                HtmlEntityInline entity => new Run(entity.Transcoded.ToString()),
                _ => null
            };
            if (output != null) target.Add(output);
            else if (inline is ContainerInline nested)
            {
                var span = inline is EmphasisInline emphasis
                    ? (emphasis.DelimiterCount == 2 ? (Span)new Bold() : new Italic())
                    : new Span();
                AddInlines(span.Inlines, nested, fontSize, inlineCode, allowLinks);
                target.Add(span);
            }
        }
    }

    private static DocumentInline RenderAutolink(AutolinkInline auto, bool allowLinks)
    {
        var text = new Run(auto.Url);
        if (!allowLinks || auto.IsEmail || WebUri(auto.Url) is not { } uri) return text;
        var link = CreateLink(uri);
        link.Inlines.Add(text);
        return link;
    }

    private static Uri? WebUri(string? address) => Uri.TryCreate(address, UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0 ? uri : null;

    private static Hyperlink CreateLink(Uri uri) => new()
    {
        NavigateUri = uri, ToolTip = uri.AbsoluteUri, Cursor = Cursors.Hand, TextDecorations = TextDecorations.Underline
    };

    internal static bool IsLinkSource(object? source)
    {
        for (var element = source as FrameworkContentElement; element != null;
            element = element.Parent as FrameworkContentElement)
        {
            if (element is Hyperlink { IsEnabled: true }) return true;
        }
        return false;
    }

    private static void OpenWebLink(object sender, RequestNavigateEventArgs args)
    {
        args.Handled = true;
        if (WebUri(args.Uri?.OriginalString) is not { } uri) return;
        try
        {
            using var browser = Process.Start(new ProcessStartInfo { FileName = uri.AbsoluteUri, UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException)
        {
            MessageBoxesManager.ShowOKOnlyMessageBoxForm(Strings.Get("MsgLaunchFailed", ex.Message), Strings.DlgLaunchError);
        }
    }
}
