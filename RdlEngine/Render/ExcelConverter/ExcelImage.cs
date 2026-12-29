using Majorsilence.Reporting.Rdl;

namespace RdlEngine.Render.ExcelConverter
{
    internal class ExcelImage
    {
        public ReportItem Item { get; set; }
        public byte[] Data { get; set; }

        public float AbsoluteTop { get; set; }
        public float AbsoluteLeft { get; set; }

        public float ImageWidth { get; set; }
        public float ImageHeight { get; set; }

        public ExcelImage(ReportItem item, byte[] data)
        {
            Item = item;
            Data = data;
        }
    }
}
