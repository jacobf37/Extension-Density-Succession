using Landis.SpatialModeling;

namespace Landis.Extension.Output.Density
{
    public class FloatPixel : Pixel
    {
        public Band<float> MapCode  = "The numeric value for each raster cell";

        public FloatPixel()
        {
            SetBands(MapCode);
        }
    }
}
