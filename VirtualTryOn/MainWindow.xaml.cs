using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;
using AForge.Video;
using AForge.Video.DirectShow;

namespace VirtualTryOn
{
    public partial class MainWindow : Window
    {
        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private BitmapImage capturedPhoto;
        private string selectedClothing;

        public MainWindow()
        {
            InitializeComponent();
            LoadCameraDevices();
            LoadClothingThumbnails();
        }

        private void LoadClothingThumbnails()
        {
            try
            {
                LoadThumbnail(TShirt1Image, "C:\\clothes\\tshirt1.png");
                LoadThumbnail(TShirt2Image, "C:\\clothes\\tshirt2.png");
                LoadThumbnail(Jacket1Image, "C:\\clothes\\jacket1.png");
                LoadThumbnail(Dress1Image, "C:\\clothes\\dress1.png");
                UpdateStatus("Clothing images loaded successfully", "Green");
            }
            catch (Exception ex)
            {
                UpdateStatus($"Warning: Some clothing images not found - {ex.Message}", "Orange");
            }
        }

        private void LoadThumbnail(Image imageControl, string path)
        {
            if (File.Exists(path))
            {
                BitmapImage bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path, UriKind.Absolute);
                bitmap.DecodePixelHeight = 80;
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                imageControl.Source = bitmap;
            }
        }

        private void UpdateStatus(string message, string color = "DarkBlue")
        {
            StatusLabel.Text = message;
            StatusLabel.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color));
        }

        private void LoadCameraDevices()
        {
            videoDevices = new FilterInfoCollection(FilterCategory.VideoInputDevice);

            if (videoDevices.Count == 0)
            {
                MessageBox.Show("No camera detected!");
                return;
            }

            foreach (FilterInfo device in videoDevices)
            {
                CameraComboBox.Items.Add(device.Name);
            }

            if (CameraComboBox.Items.Count > 0)
                CameraComboBox.SelectedIndex = 0;
        }

        private void StartCamera_Click(object sender, RoutedEventArgs e)
        {
            if (CameraComboBox.SelectedIndex < 0)
            {
                MessageBox.Show("Please select a camera first!");
                return;
            }

            if (videoSource != null && videoSource.IsRunning)
            {
                videoSource.SignalToStop();
                videoSource.WaitForStop();
            }

            videoSource = new VideoCaptureDevice(videoDevices[CameraComboBox.SelectedIndex].MonikerString);
            videoSource.NewFrame += VideoSource_NewFrame;
            videoSource.Start();

            CaptureButton.IsEnabled = true;
            UpdateStatus("Camera running - Ready to capture photo", "Green");
        }

        private void VideoSource_NewFrame(object sender, NewFrameEventArgs eventArgs)
        {
            try
            {
                BitmapImage bi;
                using (var bitmap = (System.Drawing.Bitmap)eventArgs.Frame.Clone())
                {
                    bi = BitmapToBitmapImage(bitmap);
                }

                bi.Freeze();
                Dispatcher.Invoke(() => CameraFeed.Source = bi);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Error: {ex.Message}");
            }
        }

        private async void CapturePhoto_Click(object sender, RoutedEventArgs e)
        {
            if (CameraFeed.Source != null)
            {
                UpdateStatus("Capturing photo...", "Orange");

                capturedPhoto = (BitmapImage)CameraFeed.Source;
                PhotoDisplay.Source = capturedPhoto;
                PhotoDisplay.Visibility = Visibility.Visible;

                // Stop camera after capture (async to avoid blocking)
                if (videoSource != null && videoSource.IsRunning)
                {
                    await System.Threading.Tasks.Task.Run(() =>
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    });
                }

                CameraFeed.Source = null;
                UpdateStatus($"✓ Photo captured ({capturedPhoto.PixelWidth}x{capturedPhoto.PixelHeight}) - Select clothing from right panel", "Green");
            }
            else
            {
                UpdateStatus("Error: No camera feed available", "Red");
            }
        }

        private void ClothingButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            selectedClothing = btn.Tag.ToString();

            if (capturedPhoto == null)
            {
                UpdateStatus("Error: Please capture a photo first!", "Red");
                MessageBox.Show("Please capture a photo first!");
                return;
            }

            UpdateStatus($"Applying clothing overlay...", "Orange");
            ApplyClothingOverlay(selectedClothing);
        }

        private void ApplyClothingOverlay(string clothingPath)
        {
            try
            {
                // Check if file exists
                if (!File.Exists(clothingPath))
                {
                    UpdateStatus($"Error: File not found - {Path.GetFileName(clothingPath)}", "Red");
                    MessageBox.Show($"Clothing file not found!\nLooking for: {clothingPath}\n\nPlease check:\n1. File exists in C:\\clothes\n2. Filename matches exactly (including extension)");
                    return;
                }

                // Create a DrawingVisual to combine images
                DrawingVisual visual = new DrawingVisual();
                using (DrawingContext context = visual.RenderOpen())
                {
                    // Draw the captured photo
                    context.DrawImage(capturedPhoto, new Rect(0, 0, capturedPhoto.PixelWidth, capturedPhoto.PixelHeight));

                    // Load and draw clothing overlay
                    BitmapImage clothing = new BitmapImage(new Uri(clothingPath, UriKind.Absolute));

                    // Position clothing in the center-top area (adjust as needed)
                    double clothingWidth = capturedPhoto.PixelWidth * 0.6;
                    double clothingHeight = clothing.PixelHeight * (clothingWidth / clothing.PixelWidth);
                    double x = (capturedPhoto.PixelWidth - clothingWidth) / 2;
                    double y = capturedPhoto.PixelHeight * 0.15;

                    context.DrawImage(clothing, new Rect(x, y, clothingWidth, clothingHeight));
                }

                // Render to bitmap
                RenderTargetBitmap rtb = new RenderTargetBitmap(
                    capturedPhoto.PixelWidth,
                    capturedPhoto.PixelHeight,
                    96, 96,
                    PixelFormats.Pbgra32);
                rtb.Render(visual);

                ResultDisplay.Source = rtb;
                UpdateStatus("✓ Clothing overlay applied successfully! You can now save the result.", "Green");
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error: {ex.Message}", "Red");
                MessageBox.Show($"ERROR applying clothing:\n\n{ex.Message}");
            }
        }

        private BitmapImage BitmapToBitmapImage(System.Drawing.Bitmap bitmap)
        {
            using (MemoryStream memory = new MemoryStream())
            {
                bitmap.Save(memory, System.Drawing.Imaging.ImageFormat.Png);
                memory.Position = 0;

                BitmapImage bitmapImage = new BitmapImage();
                bitmapImage.BeginInit();
                bitmapImage.StreamSource = memory;
                bitmapImage.CacheOption = BitmapCacheOption.OnLoad;
                bitmapImage.EndInit();

                return bitmapImage;
            }
        }

        private void SaveResult_Click(object sender, RoutedEventArgs e)
        {
            if (ResultDisplay.Source == null)
            {
                UpdateStatus("Error: No result to save - Apply clothing first", "Red");
                return;
            }

            try
            {
                UpdateStatus("Saving image...", "Orange");
                string fileName = $"C:\\clothes\\TryOn_{DateTime.Now:yyyyMMdd_HHmmss}.png";
                SaveImageToFile((BitmapSource)ResultDisplay.Source, fileName);
                UpdateStatus($"✓ Image saved to: {fileName}", "Green");
                MessageBox.Show($"✓ Image saved!\n\nLocation:\n{fileName}");
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error saving: {ex.Message}", "Red");
                MessageBox.Show($"ERROR saving:\n\n{ex.Message}");
            }
        }

        private void SaveImageToFile(BitmapSource image, string filePath)
        {
            using (FileStream stream = new FileStream(filePath, FileMode.Create))
            {
                PngBitmapEncoder encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                encoder.Save(stream);
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (videoSource != null && videoSource.IsRunning)
            {
                videoSource.SignalToStop();
                videoSource.WaitForStop();
            }
            base.OnClosing(e);
        }
    }
}
