using System;
using System.Windows;
using System.Windows.Media;

namespace Keyviz.Helpers
{
    public readonly record struct LiquidGlassProfile(
        string Variant,
        LinearGradientBrush BodyBrush,
        RadialGradientBrush CausticBrush,
        LinearGradientBrush RimBrush,
        LinearGradientBrush DispersionBrush,
        LinearGradientBrush TopSheenBrush,
        LinearGradientBrush BottomCausticBrush,
        Pen InnerHighlightPen,
        Pen ChromaticCyanPen,
        Pen ChromaticVioletPen,
        double SaturationBoost,
        double DispersionMultiplier,
        double RefractionMultiplier,
        bool ShowFrostedGrain,
        double GrainOpacity,
        Color? TintColor,
        double TintStrength);

    public static class KeycapLighting
    {
        internal static LinearGradientBrush LiquidBody { get; } = Gradient(new Point(0, 0), new Point(0.35, 1),
            (0.00, 0x24FFFFFF), (0.32, 0x0E141E2B), (0.68, 0x0A141E2B), (1.00, 0x182A4864));

        internal static LinearGradientBrush LiquidRim { get; } = Gradient(new Point(0.08, 0), new Point(0.92, 1),
            (0.00, 0xD8FFFFFF), (0.22, 0x80C8E2F8), (0.50, 0x4494B2CC),
            (0.78, 0x6AA4CCF0), (1.00, 0xA8DFF4FF));

        internal static LinearGradientBrush LiquidDispersion { get; } = Gradient(new Point(0.07, 0.06), new Point(0.96, 0.9),
            (0.00, 0x56A8ECFF), (0.30, 0x3070B8E8), (0.56, 0x14507BBD), (0.82, 0x44A893E2), (1.00, 0x66C7B1F4));

        internal static RadialGradientBrush LiquidCaustic { get; } = CreateCaustic(
            Color.FromArgb(0x2A, 0xC8, 0xF2, 0xFF), Color.FromArgb(0x12, 0x88, 0xCC, 0xFF));

        private static readonly LiquidGlassProfile RegularProfile = BuildStaticProfile(
            "regular",
            LiquidBody,
            LiquidCaustic,
            LiquidRim,
            LiquidDispersion,
            topSheenAlpha: 0x2C,
            bottomCausticColor: Color.FromArgb(0x20, 0xA8, 0xEC, 0xFF),
            innerHighlightColor: Color.FromArgb(0x46, 0xFF, 0xFF, 0xFF),
            chromaCyanAlpha: 0x48,
            chromaVioletAlpha: 0x3C,
            saturationBoost: 1.16,
            dispersionMultiplier: 0.75,
            refractionMultiplier: 1.0,
            showFrostedGrain: false,
            grainOpacity: 0.0,
            tintColor: null,
            tintStrength: 0.0);

        private static readonly LiquidGlassProfile ClearProfile = BuildStaticProfile(
            "clear",
            Gradient(new Point(0, 0), new Point(0.35, 1),
                (0.00, 0x10FFFFFF), (0.45, 0x050C1420), (1.00, 0x080C1420)),
            CreateCaustic(Color.FromArgb(0x12, 0xFF, 0xFF, 0xFF), Color.FromArgb(0x06, 0xE0, 0xF2, 0xFF)),
            Gradient(new Point(0.08, 0), new Point(0.92, 1),
                (0.00, 0xE8FFFFFF), (0.28, 0x88FFFFFF), (0.55, 0x40FFFFFF), (0.82, 0x7AFFFFFF), (1.00, 0xB8FFFFFF)),
            Gradient(new Point(0.05, 0.05), new Point(0.95, 0.95),
                (0.00, 0x2EFFFFFF), (0.50, 0x0CFFFFFF), (1.00, 0x26FFFFFF)),
            topSheenAlpha: 0x1E,
            bottomCausticColor: Color.FromArgb(0x08, 0xFF, 0xFF, 0xFF),
            innerHighlightColor: Color.FromArgb(0x52, 0xFF, 0xFF, 0xFF),
            chromaCyanAlpha: 0x24,
            chromaVioletAlpha: 0x1C,
            saturationBoost: 1.06,
            dispersionMultiplier: 0.35,
            refractionMultiplier: 0.65,
            showFrostedGrain: false,
            grainOpacity: 0.0,
            tintColor: null,
            tintStrength: 0.0);

        private static readonly LiquidGlassProfile FrostedProfile = BuildStaticProfile(
            "frosted",
            Gradient(new Point(0, 0), new Point(0.35, 1),
                (0.00, 0x3C1A2434), (0.50, 0x3417202F), (1.00, 0x2E141C2A)),
            CreateCaustic(Color.FromArgb(0x1E, 0xDC, 0xE8, 0xF6), Color.FromArgb(0x0C, 0xB8, 0xCE, 0xE6)),
            Gradient(new Point(0.08, 0), new Point(0.92, 1),
                (0.00, 0xC8FFFFFF), (0.28, 0x7EC8D8EC), (0.55, 0x4C9EB4CC), (0.82, 0x6EB8CCE2), (1.00, 0xA2E2EEF8)),
            Gradient(new Point(0.05, 0.05), new Point(0.95, 0.95),
                (0.00, 0x30E2EEF8), (0.50, 0x10B0C4DA), (1.00, 0x26D0E2F2)),
            topSheenAlpha: 0x24,
            bottomCausticColor: Color.FromArgb(0x14, 0xD8, 0xE8, 0xF8),
            innerHighlightColor: Color.FromArgb(0x3E, 0xF0, 0xF6, 0xFF),
            chromaCyanAlpha: 0x18,
            chromaVioletAlpha: 0x14,
            saturationBoost: 1.10,
            dispersionMultiplier: 0.25,
            refractionMultiplier: 0.55,
            showFrostedGrain: true,
            grainOpacity: 0.42,
            tintColor: Color.FromRgb(0xDC, 0xE8, 0xF6),
            tintStrength: 0.10);

        private static readonly LiquidGlassProfile ObsidianProfile = BuildStaticProfile(
            "obsidian",
            Gradient(new Point(0, 0), new Point(0.35, 1),
                (0.00, 0x560B101B), (0.50, 0x4C090D17), (1.00, 0x42070B14)),
            CreateCaustic(Color.FromArgb(0x1E, 0x94, 0xA3, 0xB8), Color.FromArgb(0x0A, 0x47, 0x55, 0x69)),
            Gradient(new Point(0.08, 0), new Point(0.92, 1),
                (0.00, 0xCCFFFFFF), (0.24, 0x6E94A3B8), (0.54, 0x3864748B), (0.82, 0x5894A3B8), (1.00, 0x80CBD5E1)),
            Gradient(new Point(0.05, 0.05), new Point(0.95, 0.95),
                (0.00, 0x36FFFFFF), (0.50, 0x0C334155), (1.00, 0x2694A3B8)),
            topSheenAlpha: 0x20,
            bottomCausticColor: Color.FromArgb(0x10, 0xCB, 0xD5, 0xE1),
            innerHighlightColor: Color.FromArgb(0x36, 0xFF, 0xFF, 0xFF),
            chromaCyanAlpha: 0x26,
            chromaVioletAlpha: 0x20,
            saturationBoost: 1.08,
            dispersionMultiplier: 0.40,
            refractionMultiplier: 0.70,
            showFrostedGrain: false,
            grainOpacity: 0.0,
            tintColor: Color.FromRgb(0x0A, 0x0F, 0x1A),
            tintStrength: 0.38);

        private static readonly LiquidGlassProfile PrismProfile = BuildStaticProfile(
            "prism",
            Gradient(new Point(0, 0), new Point(0.35, 1),
                (0.00, 0x2ADAF4FF), (0.35, 0x121A2438), (0.72, 0x142A1E44), (1.00, 0x2434628A)),
            CreateCaustic(Color.FromArgb(0x3A, 0xA8, 0xEE, 0xFF), Color.FromArgb(0x1E, 0xC0, 0x84, 0xFC)),
            Gradient(new Point(0.06, 0), new Point(0.94, 1),
                (0.00, 0xF0FFFFFF), (0.20, 0xB838E8FF), (0.48, 0x70818CF8), (0.76, 0xA8F472B6), (1.00, 0xD6C4FAFF)),
            Gradient(new Point(0.05, 0.05), new Point(0.95, 0.95),
                (0.00, 0x8838E8FF), (0.34, 0x52818CF8), (0.68, 0x58E879F9), (1.00, 0x8434D399)),
            topSheenAlpha: 0x30,
            bottomCausticColor: Color.FromArgb(0x30, 0xB4, 0x9C, 0xFF),
            innerHighlightColor: Color.FromArgb(0x58, 0xFF, 0xFF, 0xFF),
            chromaCyanAlpha: 0x7E,
            chromaVioletAlpha: 0x72,
            saturationBoost: 1.26,
            dispersionMultiplier: 1.65,
            refractionMultiplier: 1.35,
            showFrostedGrain: false,
            grainOpacity: 0.0,
            tintColor: null,
            tintStrength: 0.0);

        private static Color _cachedTintAccent;
        private static LiquidGlassProfile? _cachedTintProfile;

        public static string NormalizeLiquidVariant(string? variant)
        {
            return (variant?.Trim().ToLowerInvariant()) switch
            {
                "clear" => "clear",
                "frosted" => "frosted",
                "tinted" => "tinted",
                "obsidian" => "obsidian",
                "prism" => "prism",
                _ => "regular"
            };
        }

        public static (int BlurRadius, double Dispersion, double Refraction) GetLiquidVariantDefaults(string? variant) =>
            NormalizeLiquidVariant(variant) switch
            {
                "clear" => (1, 0.15, 0.70),
                "frosted" => (10, 0.10, 0.60),
                "tinted" => (6, 0.35, 1.00),
                "obsidian" => (6, 0.20, 0.80),
                "prism" => (4, 0.85, 1.35),
                _ => (4, 0.35, 0.95)
            };

        public static LiquidGlassProfile GetLiquidGlassProfile(string? variant, Color accentColor)
        {
            string norm = NormalizeLiquidVariant(variant);
            switch (norm)
            {
                case "clear": return ClearProfile;
                case "frosted": return FrostedProfile;
                case "obsidian": return ObsidianProfile;
                case "prism": return PrismProfile;
                case "tinted":
                    if (_cachedTintProfile.HasValue && _cachedTintAccent == accentColor)
                    {
                        return _cachedTintProfile.Value;
                    }
                    var built = BuildTintedProfile(accentColor);
                    _cachedTintAccent = accentColor;
                    _cachedTintProfile = built;
                    return built;
                default:
                    return RegularProfile;
            }
        }

        private static LiquidGlassProfile BuildTintedProfile(Color accent)
        {
            var lit = Toward(accent, Colors.White, 0.45);
            var deep = Toward(accent, Color.FromRgb(0x0F, 0x17, 0x2A), 0.35);
            var body = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0.35, 1) };
            body.GradientStops.Add(new GradientStop(Alpha(lit, 0x32), 0.00));
            body.GradientStops.Add(new GradientStop(Alpha(accent, 0x16), 0.50));
            body.GradientStops.Add(new GradientStop(Alpha(deep, 0x28), 1.00));
            body.Freeze();

            var rim = new LinearGradientBrush { StartPoint = new Point(0.08, 0), EndPoint = new Point(0.92, 1) };
            rim.GradientStops.Add(new GradientStop(Alpha(Toward(accent, Colors.White, 0.78), 0xE2), 0.00));
            rim.GradientStops.Add(new GradientStop(Alpha(lit, 0x86), 0.30));
            rim.GradientStops.Add(new GradientStop(Alpha(accent, 0x4A), 0.62));
            rim.GradientStops.Add(new GradientStop(Alpha(Toward(accent, Colors.White, 0.60), 0xB4), 1.00));
            rim.Freeze();

            var disp = new LinearGradientBrush { StartPoint = new Point(0.06, 0.06), EndPoint = new Point(0.94, 0.94) };
            disp.GradientStops.Add(new GradientStop(Alpha(lit, 0x52), 0.00));
            disp.GradientStops.Add(new GradientStop(Alpha(accent, 0x22), 0.52));
            disp.GradientStops.Add(new GradientStop(Alpha(Toward(accent, Colors.White, 0.52), 0x4C), 1.00));
            disp.Freeze();

            return BuildStaticProfile(
                "tinted",
                body,
                CreateCaustic(Alpha(lit, 0x28), Alpha(accent, 0x10)),
                rim,
                disp,
                topSheenAlpha: 0x28,
                bottomCausticColor: Alpha(lit, 0x22),
                innerHighlightColor: Alpha(Toward(accent, Colors.White, 0.72), 0x46),
                chromaCyanAlpha: 0x3E,
                chromaVioletAlpha: 0x36,
                saturationBoost: 1.28,
                dispersionMultiplier: 0.65,
                refractionMultiplier: 1.0,
                showFrostedGrain: false,
                grainOpacity: 0.0,
                tintColor: accent,
                tintStrength: 0.18);
        }

        private static LiquidGlassProfile BuildStaticProfile(
            string variant,
            LinearGradientBrush body,
            RadialGradientBrush caustic,
            LinearGradientBrush rim,
            LinearGradientBrush dispersion,
            byte topSheenAlpha,
            Color bottomCausticColor,
            Color innerHighlightColor,
            byte chromaCyanAlpha,
            byte chromaVioletAlpha,
            double saturationBoost,
            double dispersionMultiplier,
            double refractionMultiplier,
            bool showFrostedGrain,
            double grainOpacity,
            Color? tintColor,
            double tintStrength)
        {
            var topSheen = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            topSheen.GradientStops.Add(new GradientStop(Color.FromArgb(topSheenAlpha, 0xFF, 0xFF, 0xFF), 0.00));
            topSheen.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(topSheenAlpha * 0.35), 0xF0, 0xF8, 0xFF), 0.16));
            topSheen.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0xFF, 0xFF, 0xFF), 0.38));
            topSheen.Freeze();

            var botCaustic = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
            botCaustic.GradientStops.Add(new GradientStop(Alpha(bottomCausticColor, 0x00), 0.64));
            botCaustic.GradientStops.Add(new GradientStop(Alpha(bottomCausticColor, (byte)(bottomCausticColor.A * 0.45)), 0.86));
            botCaustic.GradientStops.Add(new GradientStop(bottomCausticColor, 1.00));
            botCaustic.Freeze();

            var innerPen = CreateFrozenPen(innerHighlightColor, 0.9);
            var cyanPen = CreateFrozenPen(Color.FromArgb(chromaCyanAlpha, 0x38, 0xE8, 0xFF), 1.15);
            var violetPen = CreateFrozenPen(Color.FromArgb(chromaVioletAlpha, 0xC0, 0x84, 0xFC), 1.15);

            return new LiquidGlassProfile(
                variant,
                body,
                caustic,
                rim,
                dispersion,
                topSheen,
                botCaustic,
                innerPen,
                cyanPen,
                violetPen,
                saturationBoost,
                dispersionMultiplier,
                refractionMultiplier,
                showFrostedGrain,
                grainOpacity,
                tintColor,
                tintStrength);
        }

        private static Pen CreateFrozenPen(Color color, double thickness)
        {
            var pen = new Pen(UiHelpers.GetFrozenBrush(color), thickness) { LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
        }

        internal static Color Toward(Color color, Color target, double weight) => Color.FromRgb(
            (byte)Math.Round(color.R + (target.R - color.R) * weight),
            (byte)Math.Round(color.G + (target.G - color.G) * weight),
            (byte)Math.Round(color.B + (target.B - color.B) * weight));

        internal static Color Alpha(Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);

        internal static LinearGradientBrush EffectRim(Color accent, bool soft = false)
        {
            var cool = Toward(accent, Colors.Aqua, 0.35);
            var warm = Toward(accent, Colors.Orchid, 0.55);
            var brush = new LinearGradientBrush { StartPoint = new Point(0.04, 0.08), EndPoint = new Point(0.94, 0.95) };
            brush.GradientStops.Add(new GradientStop(Alpha(Toward(accent, Colors.White, 0.82), soft ? (byte)90 : (byte)255), 0));
            brush.GradientStops.Add(new GradientStop(Alpha(cool, soft ? (byte)74 : (byte)240), 0.25));
            brush.GradientStops.Add(new GradientStop(Alpha(accent, soft ? (byte)33 : (byte)112), 0.58));
            brush.GradientStops.Add(new GradientStop(Alpha(warm, soft ? (byte)90 : (byte)235), 0.83));
            brush.GradientStops.Add(new GradientStop(Alpha(Toward(warm, Colors.White, 0.62), soft ? (byte)80 : (byte)250), 1));
            brush.Freeze();
            return brush;
        }

        private static RadialGradientBrush CreateCaustic(Color inner, Color mid)
        {
            var brush = new RadialGradientBrush
            {
                Center = new Point(0.70, 0.98),
                GradientOrigin = new Point(0.81, 0.97),
                RadiusX = 0.72,
                RadiusY = 0.47
            };
            brush.GradientStops.Add(new GradientStop(inner, 0));
            brush.GradientStops.Add(new GradientStop(mid, 0.34));
            brush.GradientStops.Add(new GradientStop(Alpha(mid, 0), 1));
            brush.Freeze();
            return brush;
        }

        private static LinearGradientBrush Gradient(Point start, Point end, params (double Offset, uint Argb)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = start, EndPoint = end };
            foreach (var (offset, argb) in stops)
                brush.GradientStops.Add(new GradientStop(Color.FromArgb(
                    (byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb), offset));
            brush.Freeze();
            return brush;
        }
    }
}
