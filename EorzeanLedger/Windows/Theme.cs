using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Colors;
using Dalamud.Interface.ManagedFontAtlas;

namespace EorzeanLedger.Windows;

public enum UiTheme { Dalamud, Light, Dark }

/// <summary>
/// The plugin's look. Light is the website's parchment page, Dark its leather binding, and Dalamud
/// leaves the stock style and font alone. Code asks for colours by role (Accent, Muted, Good...).
/// </summary>
public sealed class Theme : IDisposable
{
    private sealed record Palette(
        Vector4 Background, Vector4 Panel, Vector4 Frame, Vector4 Text, Vector4 Muted, Vector4 Faint,
        Vector4 Accent, Vector4 Rule, Vector4 Highlight, Vector4 Good, Vector4 Bad, Vector4 Title);

    private static readonly Palette LightPalette = new(
        Background: Rgb(0xf1e6cd), Panel: Rgb(0xe6d8b7), Frame: Rgb(0xd6c39a), Text: Rgb(0x362a1b), Muted: Rgb(0x6f5b3e),
        Faint: Rgb(0xa3906c), Accent: Rgb(0x4c3520), Rule: Rgb(0x9a7a2f), Highlight: Rgb(0xc8a44e), Good: Rgb(0x3d6b40),
        Bad: Rgb(0x8a2e22), Title: Rgb(0xd6c39a));

    private static readonly Palette DarkPalette = new(
        Background: Rgb(0x1f150c), Panel: Rgb(0x2a1b0d), Frame: Rgb(0x3c2915), Text: Rgb(0xf1e6cd), Muted: Rgb(0xc6b58b),
        Faint: Rgb(0x8c7856), Accent: Rgb(0xc8a44e), Rule: Rgb(0x9a7a2f), Highlight: Rgb(0xc8a44e), Good: Rgb(0x8cc28f),
        Bad: Rgb(0xe07b6a), Title: Rgb(0x140c06));

    private static readonly Palette DalamudPalette = new(
        Background: Vector4.Zero, Panel: Vector4.Zero, Frame: Vector4.Zero, Text: ImGuiColors.DalamudWhite, Muted: ImGuiColors.DalamudGrey,
        Faint: ImGuiColors.DalamudGrey3, Accent: ImGuiColors.DalamudWhite, Rule: ImGuiColors.DalamudGrey3, Highlight: ImGuiColors.ParsedGold,
        Good: ImGuiColors.HealerGreen, Bad: ImGuiColors.DalamudRed, Title: Vector4.Zero);

    private static UiTheme Mode => Plugin.Configuration.UiTheme;

    private static Palette Current => Mode switch
    {
        UiTheme.Light => LightPalette,
        UiTheme.Dark => DarkPalette,
        _ => DalamudPalette,
    };

    public static Vector4 Accent => Current.Accent;
    public static Vector4 Muted => Current.Muted;
    public static Vector4 Faint => Current.Faint;
    public static Vector4 Rule => Current.Rule;
    public static Vector4 Good => Current.Good;
    public static Vector4 Bad => Current.Bad;

    private static readonly (ImGuiStyleVar, float)[] Floats =
    [
        (ImGuiStyleVar.WindowRounding, 6),
        (ImGuiStyleVar.ChildRounding, 4),
        (ImGuiStyleVar.FrameRounding, 4),
        (ImGuiStyleVar.PopupRounding, 4),
        (ImGuiStyleVar.GrabRounding, 4),
        (ImGuiStyleVar.TabRounding, 4),
        (ImGuiStyleVar.ScrollbarRounding, 6),
        (ImGuiStyleVar.ScrollbarSize, 12),
        (ImGuiStyleVar.WindowBorderSize, 1),
        (ImGuiStyleVar.ChildBorderSize, 1),
        (ImGuiStyleVar.FrameBorderSize, 1),
    ];

    // Title bar height comes from the font and FramePadding, so those are pushed only inside the window (PushContent).
    private static readonly (ImGuiStyleVar, Vector2)[] Vectors =
    [
        (ImGuiStyleVar.WindowPadding, new Vector2(14, 12)),
    ];

    private static readonly (ImGuiStyleVar, Vector2)[] ContentVectors =
    [
        (ImGuiStyleVar.FramePadding, new Vector2(10, 5)),
        (ImGuiStyleVar.ItemSpacing, new Vector2(10, 7)),
        (ImGuiStyleVar.CellPadding, new Vector2(6, 5)),
    ];

    private readonly IFontHandle body;
    private readonly IFontHandle heading;
    private readonly IFontHandle title;

    public Theme()
    {
        var fonts = Path.Combine(Plugin.PluginInterface.AssemblyLocation.Directory!.FullName, "Fonts");
        body = Font(Path.Combine(fonts, "EBGaramond.ttf"), 19);
        heading = Font(Path.Combine(fonts, "IMFellEnglish.ttf"), 23);
        title = Font(Path.Combine(fonts, "IMFellEnglish.ttf"), 30);
    }

    // Dalamud's own glyphs fill in what the book fonts lack (game symbols, CJK names).
    private static IFontHandle Font(string path, float sizePx) =>
        Plugin.PluginInterface.UiBuilder.FontAtlas.NewDelegateFontHandle(e => e.OnPreBuild(tk =>
        {
            var config = new SafeFontConfig { SizePx = sizePx };
            var font = tk.AddFontFromFile(path, config);
            config.MergeFont = font;
            tk.AddGameSymbol(config);
            tk.AttachExtraGlyphsForDalamudLanguage(config);
            tk.Font = font;
        }));

    public void Dispose()
    {
        body.Dispose();
        heading.Dispose();
        title.Dispose();
    }

    public IDisposable PushHeading() => Mode == UiTheme.Dalamud ? Empty : heading.Push();

    public IDisposable PushTitle() => Mode == UiTheme.Dalamud ? Empty : title.Push();

    /// <summary>Pushes the body font and spacing inside a window's Draw; dispose before Draw returns.</summary>
    public IDisposable PushContent()
    {
        if (Mode == UiTheme.Dalamud)
            return Empty;
        foreach (var (style, value) in ContentVectors)
            ImGui.PushStyleVar(style, value);
        return new ContentPop(body.Push());
    }

    private sealed class ContentPop(IDisposable font) : IDisposable
    {
        public void Dispose()
        {
            font.Dispose();
            ImGui.PopStyleVar(ContentVectors.Length);
        }
    }

    /// <summary>Pushes the colours and window chrome for one window; dispose after the window ends.</summary>
    public IDisposable Push()
    {
        // Only the window background fades; text and frames stay solid.
        ImGui.SetNextWindowBgAlpha(Math.Clamp(Plugin.Configuration.BackgroundOpacity, 0.2f, 1f));
        if (Mode == UiTheme.Dalamud)
            return Empty;
        var colors = Colors(Current);
        foreach (var (col, value) in colors)
            ImGui.PushStyleColor(col, value);
        foreach (var (style, value) in Floats)
            ImGui.PushStyleVar(style, value);
        foreach (var (style, value) in Vectors)
            ImGui.PushStyleVar(style, value);
        return new Pop(colors.Length);
    }

    private static (ImGuiCol, Vector4)[] Colors(Palette p) =>
    [
        (ImGuiCol.Text, p.Text),
        (ImGuiCol.TextDisabled, p.Muted),
        (ImGuiCol.WindowBg, p.Background),
        (ImGuiCol.ChildBg, Vector4.Zero),
        (ImGuiCol.PopupBg, p.Panel),
        (ImGuiCol.Border, Alpha(p.Muted, 0.45f)),
        (ImGuiCol.FrameBg, Alpha(p.Panel, 0.9f)),
        (ImGuiCol.FrameBgHovered, p.Frame),
        (ImGuiCol.FrameBgActive, p.Frame),
        (ImGuiCol.TitleBg, p.Title),
        (ImGuiCol.TitleBgActive, p.Title),
        (ImGuiCol.TitleBgCollapsed, p.Title),
        (ImGuiCol.MenuBarBg, p.Panel),
        (ImGuiCol.ScrollbarBg, Alpha(p.Panel, 0.6f)),
        (ImGuiCol.ScrollbarGrab, p.Faint),
        (ImGuiCol.ScrollbarGrabHovered, p.Muted),
        (ImGuiCol.ScrollbarGrabActive, p.Accent),
        (ImGuiCol.CheckMark, p.Accent),
        (ImGuiCol.SliderGrab, p.Rule),
        (ImGuiCol.SliderGrabActive, p.Accent),
        (ImGuiCol.Button, Alpha(p.Frame, 0.65f)),
        (ImGuiCol.ButtonHovered, Alpha(p.Highlight, 0.55f)),
        (ImGuiCol.ButtonActive, Alpha(p.Rule, 0.75f)),
        (ImGuiCol.Header, Alpha(p.Rule, 0.2f)),
        (ImGuiCol.HeaderHovered, Alpha(p.Rule, 0.3f)),
        (ImGuiCol.HeaderActive, Alpha(p.Rule, 0.4f)),
        (ImGuiCol.Separator, Alpha(p.Muted, 0.35f)),
        (ImGuiCol.SeparatorHovered, p.Rule),
        (ImGuiCol.SeparatorActive, p.Accent),
        (ImGuiCol.ResizeGrip, Alpha(p.Muted, 0.25f)),
        (ImGuiCol.ResizeGripHovered, p.Rule),
        (ImGuiCol.ResizeGripActive, p.Accent),
        (ImGuiCol.Tab, Alpha(p.Frame, 0.5f)),
        (ImGuiCol.TabHovered, Alpha(p.Highlight, 0.55f)),
        (ImGuiCol.TabActive, p.Frame),
        (ImGuiCol.TabUnfocused, Alpha(p.Frame, 0.5f)),
        (ImGuiCol.TabUnfocusedActive, p.Frame),
        (ImGuiCol.PlotHistogram, p.Rule),
        (ImGuiCol.TableHeaderBg, p.Panel),
        (ImGuiCol.TableBorderStrong, Alpha(p.Muted, 0.45f)),
        (ImGuiCol.TableBorderLight, Alpha(p.Muted, 0.25f)),
        (ImGuiCol.TableRowBg, Vector4.Zero),
        (ImGuiCol.TableRowBgAlt, Alpha(p.Panel, 0.45f)),
        (ImGuiCol.TextSelectedBg, Alpha(p.Highlight, 0.45f)),
    ];

    private static readonly IDisposable Empty = new Pop(0, styles: false);

    private sealed class Pop(int colors, bool styles = true) : IDisposable
    {
        public void Dispose()
        {
            if (!styles)
                return;
            ImGui.PopStyleVar(Floats.Length + Vectors.Length);
            ImGui.PopStyleColor(colors);
        }
    }

    private static Vector4 Alpha(Vector4 color, float alpha) => color with { W = alpha };

    private static Vector4 Rgb(uint hex) => new(((hex >> 16) & 0xff) / 255f, ((hex >> 8) & 0xff) / 255f, (hex & 0xff) / 255f, 1f);
}
