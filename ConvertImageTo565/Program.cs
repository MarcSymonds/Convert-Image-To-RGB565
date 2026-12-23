using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

#pragma warning disable CA1416 // Validate platform compatibility

namespace ConvertImageTo565 {

	internal class Program {
		static void Main(string[] args) {
			if (args.Length < 2) {
				Console.WriteLine("Usage: ConvertImageTo565 <input_image> <output_file>");
				return;
			}

			if (!File.Exists(args[0])) {
				Console.WriteLine($"Input image file '{args[0]}' does not exist.");
				return;
			}

			Image img = Image.FromFile(args[0]);

			int targetWidth = img.Width;
			int targetHeight = img.Height;

			double ratioX = (double)240 / img.Width;
			double ratioY = (double)240 / img.Height;
			double ratio = Math.Min(ratioX, ratioY);

			targetWidth = (int)(targetWidth * ratio);
			targetHeight = (int)(targetHeight * ratio);

			Bitmap destImage = ScaleLoadedImage(img, targetWidth, targetHeight);
			byte[] rawBytes = ConvertTo565(destImage, 240, 240, bigEndian: true, swapRedBlue: true);


			Output565Data(args[0], args[1], rawBytes, targetWidth, targetHeight);
		}

		private static Bitmap ScaleLoadedImage(Image img, int targetWidth, int targetHeight) {
			Bitmap destImage = new Bitmap(240, 240, PixelFormat.Format16bppRgb565);
			Rectangle destRect = new Rectangle(0, 0, 240, 240);

			destImage.SetResolution(img.HorizontalResolution, img.VerticalResolution);

			using (var graphics = Graphics.FromImage(destImage)) {
				graphics.CompositingMode = CompositingMode.SourceCopy;
				graphics.CompositingQuality = CompositingQuality.HighQuality;
				graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
				graphics.SmoothingMode = SmoothingMode.HighQuality;
				graphics.PixelOffsetMode = PixelOffsetMode.HighQuality;

				//graphics.ScaleTransform((float)targetWidth / img.Width, (float)targetHeight / img.Height);

				using (var wrapMode = new ImageAttributes()) {
					wrapMode.SetWrapMode(WrapMode.TileFlipXY);
					graphics.DrawImage(img, destRect, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, wrapMode);
				}
			}

			return destImage;
		}

		private static byte[] ConvertTo565(Bitmap destImage, int targetWidth, int targetHeight, bool bigEndian, bool swapRedBlue) {
			// Lock the bitmap bits in memory to read raw pixel data
			//
			BitmapData bmpData = destImage.LockBits(
				 new Rectangle(0, 0, targetWidth, targetHeight),
				 ImageLockMode.ReadOnly,
				 PixelFormat.Format16bppRgb565);

			int bytesPerPixel = 2;
			int totalBytes = targetWidth * targetHeight * bytesPerPixel;
			byte[] rawBytes = new byte[totalBytes];

			try {
				// Copy row by row to ignore any 4-byte memory alignment padding (Stride).
				//
				IntPtr ptr = bmpData.Scan0;
				for (int y = 0; y < targetHeight; y++)
					Marshal.Copy(ptr + (y * bmpData.Stride), rawBytes, y * targetWidth * bytesPerPixel, targetWidth * bytesPerPixel);

				// As well as swapping the bytes for big-endian format, we can also swap the red and blue channels.
				//
				if (bigEndian || swapRedBlue) {
					for (int i = 0; i < totalBytes; i += 2) {
						byte temp1 = bigEndian ? rawBytes[i + 1] : rawBytes[i];
						byte temp2 = bigEndian ? rawBytes[i] : rawBytes[i + 1];

						if (swapRedBlue) {
							byte r = (byte)(temp1 & 0b11111000);
							byte b = (byte)(temp2 & 0b00011111);

							temp1 = (byte)(b << 3 | (byte)(temp1 & 0b00000111));
							temp2 = (byte)(r >> 3 | (byte)(temp2 & 0b11100000));
						}

						rawBytes[i] = temp1;
						rawBytes[i + 1] = temp2;
					}
				}
			}
			finally {
				destImage.UnlockBits(bmpData);
			}

			return rawBytes;
		}

		static void Output565Data(string inputFile, string outputFile, byte[] rawBytes, int targetWidth, int targetHeight) {
			byte[] commaSpace = new byte[] { 0x2C, 0x20 }; // Comma and space in ASCII
			byte[] lineBreak = new byte[] { 0x0D, 0x0A }; // Carriage return and new line in ASCII	
			byte[] header = Encoding.ASCII.GetBytes($"// Converted from {inputFile} [{targetWidth}x{targetHeight}]-[{targetWidth}x{targetHeight}] to 16-bit RGB565 format");

			string name = Path.GetFileNameWithoutExtension(outputFile);

			byte[] definition = Encoding.ASCII.GetBytes($"const uint16_t {name}_Data[] PROGMEM = {{");

			int lineCount = 0;

			using (FileStream fs = new FileStream(outputFile, FileMode.Create, FileAccess.Write)) {
				fs.Write(header, 0, header.Length);
				fs.Write(lineBreak, 0, lineBreak.Length);

				fs.Write(definition, 0, definition.Length);
				fs.Write(lineBreak, 0, lineBreak.Length);

				for (int i = 0; i < rawBytes.Length; i += 2) {
					uint pixelValue = (uint)(rawBytes[i] << 8 | rawBytes[i + 1]);

					if (i > 0)
						fs.Write(commaSpace, 0, commaSpace.Length);

					if (lineCount >= 20) {
						fs.WriteByte(0x0D); // Carriage return	
						fs.WriteByte(0x0A); // New line
						lineCount = 0;
					}

					byte[] pixelBytes = Encoding.ASCII.GetBytes(string.Format("0x{0:x04}", pixelValue));
					fs.Write(pixelBytes, 0, pixelBytes.Length);

					++lineCount;
				}

				fs.Write(lineBreak, 0, lineBreak.Length);
				fs.Write(Encoding.ASCII.GetBytes("};"), 0, "};".Length);

				fs.Close();
			}
		}
	}
}
