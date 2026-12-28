// ZXing.Net 0.16.11 裁剪版（上游 Source/lib/MultiFormatReader.cs，Apache-2.0）。
// 本项目只解网盘分享二维码，故只保留 QR_CODE 路径，其余码制的 reader 与依赖全部移除。

using System.Collections.Generic;

using ZXing.QrCode;

namespace ZXing
{
    public sealed class MultiFormatReader : Reader
    {
        private readonly QRCodeReader qrReader = new QRCodeReader();
        private IDictionary<DecodeHintType, object> hints;

        public Result decode(BinaryBitmap image)
        {
            hints = null;
            return qrReader.decode(image, hints);
        }

        public Result decode(BinaryBitmap image, IDictionary<DecodeHintType, object> hints)
        {
            this.hints = hints;
            return qrReader.decode(image, hints);
        }

        public Result decodeWithState(BinaryBitmap image)
        {
            return qrReader.decode(image, hints);
        }

        public IDictionary<DecodeHintType, object> Hints
        {
            set { hints = value; }
        }

        public void reset()
        {
            qrReader.reset();
        }
    }
}
