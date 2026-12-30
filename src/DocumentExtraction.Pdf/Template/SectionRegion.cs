using System.Drawing;

namespace DocumentExtraction.Pdf.Template
{
    public class SectionRegion
    {
        public float X { get; set; }
        public float Y { get; set; }
        public float PureX { get; set; }
        public float PureY { get; set; }
        public float AdjustedX { get; set; }
        public float AdjustedY { get; set; }

        public float Width { get; set; }
        public float Height { get; set; }

        public SectionRegion() 
        {
            this.X = 0;
            this.Y = 0;
            this.Width = 0;
            this.Height = 0;
        }

        public SectionRegion(RectangleF rect)
        {
            this.X = rect.X;
            this.Y = rect.Y;
            this.Width = rect.Width;
            this.Height = rect.Height;
        }

        public bool IsEmpty
        {
            get { return this.RectangleF.IsEmpty; }
        }

        public RectangleF RectangleF
        {
            get
            {
                if (this.AdjustedX == 0 && this.AdjustedY == 0)
                {
                    // Returning the original position if "ApplyPureXY()" method has not been called
                    return new RectangleF(this.X, this.Y, this.Width, this.Height);
                }
                else
                {
                    return new RectangleF(this.AdjustedX, this.AdjustedY, this.Width, this.Height);
                }
            }
        }

        public void SetPureXY(float offsetX, float offsetY)
        {
            this.PureX = this.X - offsetX;
            this.PureY = this.Y - offsetY;
        }

        public void ApplyPureXY(float offsetX, float offsetY)
        {
            this.AdjustedX = this.PureX + offsetX;
            this.AdjustedY = this.PureY + offsetY;
        }

        public void ResetPureXY()
        {
            this.PureX = 0;
            this.PureY = 0;
        }
    }
}
