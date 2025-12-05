using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using System.Windows.Navigation;
using System.Windows.Shapes;
using static System.Net.Mime.MediaTypeNames;
using OpenCvSharp;
using OpenCvSharp.XImgProc;
using OpenCvSharp.Extensions;
using System.Drawing;
using System.Drawing.Imaging;

namespace Pixelator
{
    /// <summary>
    /// Interaction logic for MainWindow.xaml
    /// </summary>
    public partial class MainWindow : System.Windows.Window
    {
        public const int NAIVE = 0;
        public const int SUPERPIXEL = 1;
        
        public BitmapImage img;
        public BitmapImage curImg;

        bool loaded = false;
        int quality = 0;
        int mode = NAIVE;

        public MainWindow()
        {
            InitializeComponent();
        }

        private BitmapImage LoadImg()
        {
            OpenFileDialog open = new OpenFileDialog
            {
                Title = "Image Select",
                Filter = "All supported graphics|*.jpg;*.jpeg;*.png|" +
                        "JPEG (*.jpg;*.jpeg)|*.jpg;*.jpeg|" +
                        "Portable Network Graphic (*.png)|*.png"
            };

            if (open.ShowDialog() == true)
            {
                BitmapImage img = new BitmapImage(new Uri(open.FileName));

                mainImg.Source = img;

                loaded = true;

                return img;
            }

            return new BitmapImage();
        }

        //simplest form of pixelation, depth controls how many pixels it simplifies, depth 0 is the same image
        private BitmapImage PixelateBasic(BitmapImage img, int depth)
        {
            //create editable version of the image
            WriteableBitmap tempImg = MakeWritable(img);

            //pad image based on depth
            WriteableBitmap paddedImg = new WriteableBitmap(img.PixelWidth + (depth * 3), img.PixelHeight + (depth * 3), tempImg.DpiX, tempImg.DpiY, PixelFormats.Bgra32, null);

            //set all pixels in the padded image to black
            for (int y = 0; y < paddedImg.PixelHeight; y++)
            {
                for (int x = 0; x < paddedImg.PixelWidth; x++)
                {
                    paddedImg.SetPixel(x, y, System.Windows.Media.Color.FromArgb(0, 0, 0, 0));
                }
            }

            //place the original image in the padded image
            for (int y = 0; y < tempImg.PixelHeight; y++)
            {
                for (int x = 0; x < tempImg.PixelWidth; x++)
                {
                    paddedImg.SetPixel(x + depth, y + depth, tempImg.GetPixel(x, y));
                }
            }

            //set the top an left pixels in the padded image to the colours inside the image for better extrapolation
            for(int y = 0; y < depth; y++)
            {
                for (int x = 0; x < tempImg.PixelWidth; x++)
                {
                    paddedImg.SetPixel(x, y, tempImg.GetPixel(x, y));
                }
            }
            for (int x = 0; x < depth; x++)
            {
                for (int y = 0; y < tempImg.PixelHeight; y++)
                {
                    paddedImg.SetPixel(x, y, tempImg.GetPixel(x, y));
                }
            }

            //same as above, for the bottom and right edges
            for (int y = tempImg.PixelWidth - depth; y < tempImg.PixelWidth + depth; y++)
            {
                for (int x = depth; x < tempImg.PixelHeight + depth; x++)
                {
                    paddedImg.SetPixel(x, y, tempImg.GetPixel(x - depth, y - depth));
                }
            }
            for (int x = tempImg.PixelWidth - depth; x < tempImg.PixelWidth + depth; x++)
            {
                for (int y = depth; y < tempImg.PixelHeight + depth; y++)
                {
                    paddedImg.SetPixel(x, y, tempImg.GetPixel(x - depth, y - depth));
                }
            }

            WriteableBitmap tempPaddedImg = paddedImg.Clone();

            //calculate the new value of the pixels (including surrounding pixels) and edit the padded image into the pixelated form
            for (int y = depth; y < tempImg.PixelHeight + depth*2-1; y+=depth*2)
            {
                for (int x = depth; x < tempImg.PixelWidth + depth*2-1; x+=depth*2)
                {
                    //summation and counter for averaging
                    int[] rgbaSum = new int[]{0,0,0,0};
                    int counter = 0;

                    //sum pixel value averages between all pixels in a depth x depth range
                    for (int i = x - depth; i < x + depth; i++)
                    {
                        for (int j = y - depth; j < y + depth; j++)
                        {
                            //sum rgb values
                            rgbaSum[0] += tempPaddedImg.GetPixel(i, j).R;
                            rgbaSum[1] += tempPaddedImg.GetPixel(i, j).G;
                            rgbaSum[2] += tempPaddedImg.GetPixel(i, j).B;
                            
                            //take only the highest transparency value
                            if (tempPaddedImg.GetPixel(i, j).A > rgbaSum[3])
                            {
                                rgbaSum[3] = tempPaddedImg.GetPixel(i, j).A;
                            }

                            counter++;
                        }
                    }

                    //get average values for rgb
                    rgbaSum[0] = (byte)Math.Clamp(rgbaSum[0] / counter, 0, 255);
                    rgbaSum[1] = (byte)Math.Clamp(rgbaSum[1] / counter, 0, 255);
                    rgbaSum[2] = (byte)Math.Clamp(rgbaSum[2] / counter, 0, 255);

                    //set image value to the average amount
                    for (int i = x - depth; i < x + depth; i++)
                    {
                        for (int j = y - depth; j < y + depth; j++)
                        {
                            paddedImg.SetPixel(i, j, System.Windows.Media.Color.FromArgb((byte)rgbaSum[3], (byte)rgbaSum[0], (byte)rgbaSum[1], (byte)rgbaSum[2]));
                        }
                    }
                }
            }

            //set the values in the original image to the processed ones in the padded image
            for (int y = 0; y < tempImg.PixelHeight; y++)
            {
                for (int x = 0; x < tempImg.PixelWidth; x++)
                {
                    tempImg.SetPixel(x, y, paddedImg.GetPixel(x, y));
                }
            }

            //convert to bitmapimage for use
            img = WritableToBitmapImage(tempImg);

            return img;
        }

        private BitmapImage PixelateSuperpixel(BitmapImage img, int depth)
        {
            //convert bitmap to a mat to work on using opencv
            Mat matImg = BitmapConverter.ToMat(ToBitmap(img));

            Cv2.CvtColor(matImg, matImg, ColorConversionCodes.RGBA2RGB);

            float compact = 10f;

            SuperpixelSLIC slic = SuperpixelSLIC.Create(matImg, SLICType.SLICO, depth, compact);

            //slic algorithm for creating superpixels
            slic.Iterate(10);

            //merge smaller areas with existing superpixels
            slic.EnforceLabelConnectivity(depth + 20);

            Mat labels = new Mat();
            slic.GetLabels(labels);

            Mat tempImg = matImg.Clone();
            Dictionary<int, (double r, double g, double b, int num)> rgbSums = new Dictionary<int, (double r, double g, double b, int num)>();

            //get the average values within each superpixel for each pixel
            for (int x = 0; x < matImg.Rows; x++)
            {
                for (int y = 0; y < matImg.Cols; y++)
                {
                    int label = labels.At<int>(x, y);
                    Vec3b colour = matImg.At<Vec3b>(x, y);

                    if (!rgbSums.ContainsKey(label))
                    {
                        rgbSums[label] = (0,0,0,0);
                    }

                    (double r, double g, double b, int num) tempSum = rgbSums[label];

                    //sum the rgb values
                    tempSum.r += colour.Item2;
                    tempSum.g += colour.Item1;
                    tempSum.b += colour.Item0;
                    tempSum.num++;

                    rgbSums[label] = tempSum;
                }
            }

            var avg = new Dictionary<int, Vec3b>();
            
            //average the colours in each superpixel
            foreach (int label in rgbSums.Keys)
            {
                (double r, double g, double b, int num) tempSum = rgbSums[label];

                avg[label] = new Vec3b((byte)(tempSum.b / tempSum.num), (byte)(tempSum.g / tempSum.num), (byte)(tempSum.r / tempSum.num));
            }

            //create the image
            for (int x = 0; x < matImg.Rows; x++)
            {
                for (int y = 0; y < matImg.Cols; y++)
                {
                    int label = labels.At<int>(x, y);

                    tempImg.Set(x, y, avg[label]);
                }
            }
            
            return ToBitmapImage(BitmapConverter.ToBitmap(tempImg));
        }

        //convert bitmapimage to writeablebitmap
        private WriteableBitmap MakeWritable(BitmapImage img)
        {
            return new WriteableBitmap(img);
        }

        //convert a writeablebitmap back into a bitmapimage so that it can be displayed, converts all images to png format
        private BitmapImage WritableToBitmapImage(WriteableBitmap img)
        {
            BitmapImage finalImg = new BitmapImage();

            using (MemoryStream stream = new MemoryStream())
            {
                //encode as a png
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(img));
                encoder.Save(stream);

                finalImg.BeginInit();

                finalImg.StreamSource = stream;
                finalImg.CacheOption = BitmapCacheOption.OnLoad;

                finalImg.EndInit();
            }

            return finalImg;
        }

        //convert a bitmapimage to a bitmap, so that it can be converted to a mat
        private System.Drawing.Bitmap ToBitmap(BitmapImage img)
        {
            using (MemoryStream outStream = new MemoryStream())
            {
                //encode as a bitmap
                BitmapEncoder enc = new BmpBitmapEncoder();
                
                enc.Frames.Add(BitmapFrame.Create(img));
                enc.Save(outStream);
                System.Drawing.Bitmap bitmap = new System.Drawing.Bitmap(outStream);

                bitmap = new System.Drawing.Bitmap(bitmap);

                return bitmap;
            }
        }

        //convert bitmap back to bitmapimage for viewing and saving
        public static BitmapImage ToBitmapImage(Bitmap bitmap)
        {
            using (var memory = new MemoryStream())
            {
                bitmap.Save(memory, ImageFormat.Png);
                memory.Position = 0;

                var img = new BitmapImage();

                img.BeginInit();

                img.StreamSource = memory;
                img.CacheOption = BitmapCacheOption.OnLoad;

                img.EndInit();
                img.Freeze();

                return img;
            }
        }

        private void Export(BitmapImage img)
        {
            SaveFileDialog saveFileDialog = new SaveFileDialog
            {
                FileName = "Output Image",
                Filter = "PNG Image (*.png)|*.png",
                DefaultExt = ".png"
            };

            if (saveFileDialog.ShowDialog() == true)
            {
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(img));

                using (FileStream fileStream = new FileStream(saveFileDialog.FileName, FileMode.Create))
                {
                    encoder.Save(fileStream);

                    MessageBox.Show("Image saved.");
                }
            }
        }

        private void Load_Click(object sender, RoutedEventArgs e)
        {
            img = LoadImg();
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {;
            if(curImg != null)
            {
                Export(curImg);
            }
            else if(curImg == null && img == null)
            {
                MessageBox.Show("Image not found.");
            }
            else
            {
                MessageBox.Show("Image has not been changed.");
            }
        }

        private void Upscale_Click(object sender, RoutedEventArgs e)
        {
            if(loaded && quality > 0)
            {
                //reduce the amount of pixels
                quality--;

                pixelization.Content = "Desired Pixelation Depth: " + quality;
            }
        }

        private void Downscale_Click(object sender, RoutedEventArgs e)
        {
            if (loaded)
            {
                //increase the amount of pixels
                quality++;

                pixelization.Content = "Desired Pixelation Depth: " + quality;
            }
        }

        private void Type_Click(object sender, RoutedEventArgs e)
        {
            switch (mode)
            {
                case NAIVE:
                    pixelationMode.Content = "Superpixel";
                    mode = SUPERPIXEL;
                    break;
                case SUPERPIXEL:
                    pixelationMode.Content = "Naive";
                    mode = NAIVE;
                    break;
                default:
                    break;
            }
        }

        private void Update_Click(object sender, RoutedEventArgs e)
        {
            if (loaded)
            {
                BitmapImage temp;

                switch(mode)
                {
                    case NAIVE:
                        temp = PixelateBasic(img, quality);
                        break;
                    case SUPERPIXEL:
                        temp = PixelateSuperpixel(img, quality);
                        break;
                    default:
                        temp = PixelateBasic(img, quality);
                        break;
                }
                
                mainImg.Source = temp;
                curImg = temp;

                pixelization.Content = "Current Pixelation Depth: " + quality;
            }
        }
    }
}
