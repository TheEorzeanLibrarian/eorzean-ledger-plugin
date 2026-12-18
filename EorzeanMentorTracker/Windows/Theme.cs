using System;
using System.IO;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.ManagedFontAtlas;

namespace EorzeanMentorTracker.Windows;

/// <summary>The website's book look (parchment, ink, gilt; EB Garamond and IM Fell English) for every plugin window.</summary>
public sealed class Theme : IDisposable
{
    public static readonly Vector4 Paper = Rgb(0xf1e6cd);
    public static readonly Vector4 PaperDark = Rgb(0xe6d8b7);
    public static readonly Vector4 PaperDeep = Rgb(0xd6c39a);
    public static readonly Vector4 Ink = Rgb(0x362a1b);
    public static readonly Vector4 Sepia = Rgb(0x6f5b3e);
    public static readonly Vector4 SepiaFaint = Rgb(0xa3906c);
    public static readonly Vector4 Leather = Rgb(0x4c3520);
    public static readonly Vector4 Gilt = Rgb(0x9a7a2f);
    public static readonly Vector4 GiltBright = Rgb(0xc8a44e);
    public static readonly Vector4 InkRed = Rgb(0x8a2e22);
    public static readonly Vector4 InkGreen = Rgb(0x3d6b40);
    public static readonly Vector4 InkOrange = Rgb(0xc2711c);

    private static readonly (ImGuiCol, Vector4)[] Colors =
    [
        (ImGuiCol.Text, Ink),
        (ImGuiCol.TextDisabled, Sepia),
        (ImGuiCol.WindowBg, Paper),
        (ImGuiCol.ChildBg, Vector4.Zero),
        (ImGuiCol.PopupBg, PaperDark),
        (ImGuiCol.Border, Alpha(Sepia, 0.45f)),
        (ImGuiCol.FrameBg, Alpha(PaperDark, 0.9f)),
        (ImGuiCol.FrameBgHovered, PaperDeep),
        (ImGuiCol.FrameBgActive, PaperDeep),
        (ImGuiCol.TitleBg, PaperDeep),
        (ImGuiCol.TitleBgActive, PaperDeep),
        (ImGuiCol.TitleBgCollapsed, PaperDeep),
        (ImGuiCol.MenuBarBg, PaperDark),
        (ImGuiCol.ScrollbarBg, Alpha(PaperDark, 0.6f)),
        (ImGuiCol.ScrollbarGrab, SepiaFaint),
        (ImGuiCol.ScrollbarGrabHovered, Sepia),
        (ImGuiCol.ScrollbarGrabActive, Leather),
        (ImGuiCol.CheckMark, Leather),
        (ImGuiCol.SliderGrab, Gilt),
        (ImGuiCol.SliderGrabActive, Leather),
        (ImGuiCol.Button, Alpha(PaperDeep, 0.65f)),
        (ImGuiCol.ButtonHovered, Alpha(GiltBright, 0.55f)),
        (ImGuiCol.ButtonActive, Alpha(Gilt, 0.75f)),
        (ImGuiCol.Header, Alpha(Gilt, 0.2f)),
        (ImGuiCol.HeaderHovered, Alpha(Gilt, 0.3f)),
        (ImGuiCol.HeaderActive, Alpha(Gilt, 0.4f)),
        (ImGuiCol.Separator, Alpha(Sepia, 0.35f)),
        (ImGuiCol.SeparatorHovered, Gilt),
        (ImGuiCol.SeparatorActive, Leather),
        (ImGuiCol.ResizeGrip, Alpha(Sepia, 0.25f)),
        (ImGuiCol.ResizeGripHovered, Gilt),
        (ImGuiCol.ResizeGripActive, Leather),
        (ImGuiCol.Tab, Alpha(PaperDeep, 0.5f)),
        (ImGuiCol.TabHovered, Alpha(GiltBright, 0.55f)),
        (ImGuiCol.TabActive, PaperDeep),
        (ImGuiCol.TabUnfocused, Alpha(PaperDeep, 0.5f)),
        (ImGuiCol.TabUnfocusedActive, PaperDeep),
        (ImGuiCol.PlotHistogram, Gilt),
        (ImGuiCol.TableHeaderBg, PaperDark),
        (ImGuiCol.TableBorderStrong, Alpha(Sepia, 0.45f)),
        (ImGuiCol.TableBorderLight, Alpha(Sepia, 0.25f)),
        (ImGuiCol.TableRowBg, Vector4.Zero),
        (ImGuiCol.TableRowBgAlt, Alpha(PaperDark, 0.45f)),
        (ImGuiCol.TextSelectedBg, Alpha(GiltBright, 0.45f)),
    ];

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

    private static readonly (ImGuiStyleVar, Vector2)[] Vectors =
    [
        (ImGuiStyleVar.WindowPadding, new Vector2(14, 12)),
        (ImGuiStyleVar.FramePadding, new Vector2(10, 5)),
        (ImGuiStyleVar.ItemSpacing, new Vector2(10, 7)),
        (ImGuiStyleVar.CellPadding, new Vector2(6, 5)),
    ];

    public IFontHandle Body { get; }
    public IFontHandle Heading { get; }
    public IFontHandle Title { get; }

    public Theme()
    {
        var fonts = Path.Combine(Plugin.PluginInterface.AssemblyLocation.Directory!.FullName, "Fonts");
        Body = Font(Path.Combine(fonts, "EBGaramond.ttf"), 19);
        Heading = Font(Path.Combine(fonts, "IMFellEnglish.ttf"), 23);
        Title = Font(Path.Combine(fonts, "IMFellEnglish.ttf"), 30);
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
        Body.Dispose();
        Heading.Dispose();
        Title.Dispose();
    }

    /// <summary>Pushes the colours, spacing and body font; dispose the result after the window ends.</summary>
    public IDisposable Push()
    {
        foreach (var (col, value) in Colors)
            ImGui.PushStyleColor(col, value);
        foreach (var (style, value) in Floats)
            ImGui.PushStyleVar(style, value);
        foreach (var (style, value) in Vectors)
            ImGui.PushStyleVar(style, value);
        var font = Body.Push();
        return new Pop(font);
    }

    private sealed class Pop(IDisposable font) : IDisposable
    {
        public void Dispose()
        {
            font.Dispose();
            ImGui.PopStyleVar(Floats.Length + Vectors.Length);
            ImGui.PopStyleColor(Colors.Length);
        }
    }

    public static Vector4 Alpha(Vector4 color, float alpha) => color with { W = alpha };

    private static Vector4 Rgb(uint hex) => new(((hex >> 16) & 0xff) / 255f, ((hex >> 8) & 0xff) / 255f, (hex & 0xff) / 255f, 1f);
}
