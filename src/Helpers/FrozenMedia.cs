using System.Windows.Media;

namespace VR.WolverineTool.Helpers
{
    /// <summary>Frozen (thread-safe, cheaper to render) brushes and geometries for static UI data.</summary>
    public static class FrozenMedia
    {
        public static SolidColorBrush Brush(byte r, byte g, byte b)
        {
            return Brush(Color.FromRgb(r, g, b));
        }

        public static SolidColorBrush Brush(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();

            return brush;
        }

        public static Geometry? Geometry(string? path)
        {
            if (path == null)
                return null;

            var geometry = System.Windows.Media.Geometry.Parse(path);
            geometry.Freeze();

            return geometry;
        }
    }
}