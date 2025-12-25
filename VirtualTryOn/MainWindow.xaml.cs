using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AForge.Video;
using AForge.Video.DirectShow;
using Newtonsoft.Json.Linq;

namespace VirtualTryOnApi4AI
{
    public partial class MainWindow : Window
    {
        private FilterInfoCollection videoDevices;
        private VideoCaptureDevice videoSource;
        private BitmapImage capturedPhoto;
        private string selectedClothing;
        private readonly HttpClient httpClient;

        // REPLACE WITH YOUR RAPIDAPI KEY
        private const string RAPIDAPI_KEY = "8ad5b3218cmsh94176533dccf707p195b69jsnf317d2ef0c01";
        private const string API_URL = "https://virtual-try-on7.p.rapidapi.com/v1/results";

        public MainWindow()
        {
            InitializeComponent();
            httpClient = new HttpClient();
            httpClient.DefaultRequestHeaders.Add("X-RapidAPI-Key", RAPIDAPI_KEY);
            httpClient.DefaultRequestHeaders.Add("X-RapidAPI-Host", "virtual-try-on7.p.rapidapi.com");
            httpClient.Timeout = TimeSpan.FromMinutes(2);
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

                // Stop camera after capture
                if (videoSource != null && videoSource.IsRunning)
                {
                    await Task.Run(() =>
                    {
                        videoSource.SignalToStop();
                        videoSource.WaitForStop();
                    });
                }

                CameraFeed.Source = null;
                UpdateStatus($"✓ Photo captured - Select clothing to try on", "Green");
            }
            else
            {
                UpdateStatus("Error: No camera feed available", "Red");
            }
        }

        private async void ClothingButton_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            selectedClothing = btn.Tag.ToString();

            if (capturedPhoto == null)
            {
                UpdateStatus("Error: Please capture a photo first!", "Red");
                MessageBox.Show("Please capture a photo first!");
                return;
            }

            UpdateStatus($"Applying AI virtual try-on (this may take 10-30 seconds)...", "Orange");
            await ApplyVirtualTryOn(selectedClothing);
        }

        private async Task ApplyVirtualTryOn(string clothingPath)
        {
            try
            {
                // Check if file exists
                if (!File.Exists(clothingPath))
                {
                    UpdateStatus($"Error: File not found - {Path.GetFileName(clothingPath)}", "Red");
                    MessageBox.Show($"Clothing file not found!\nLooking for: {clothingPath}");
                    return;
                }

                UpdateStatus("Preparing images...", "Orange");

                // Save captured photo to temp file
                string tempPersonPath = Path.Combine(Path.GetTempPath(), "person_temp.jpg");
                SaveBitmapImageToFile(capturedPhoto, tempPersonPath);

                // Create multipart form data
                using (var formData = new MultipartFormDataContent())
                {
                    // Add person image
                    var personImageContent = new ByteArrayContent(File.ReadAllBytes(tempPersonPath));
                    personImageContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/jpeg");
                    formData.Add(personImageContent, "image", "person.jpg");

                    // Add garment image
                    var garmentImageContent = new ByteArrayContent(File.ReadAllBytes(clothingPath));
                    garmentImageContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
                    formData.Add(garmentImageContent, "image-apparel", Path.GetFileName(clothingPath));

                    UpdateStatus("Sending to AI (this takes 10-30 seconds)...", "Orange");

                    // Send request
                    HttpResponseMessage response = await httpClient.PostAsync(API_URL, formData);
                    string responseBody = await response.Content.ReadAsStringAsync();

                    // Clean up temp file
                    if (File.Exists(tempPersonPath))
                        File.Delete(tempPersonPath);

                    if (!response.IsSuccessStatusCode)
                    {
                        UpdateStatus($"API Error: {response.StatusCode}", "Red");
                        MessageBox.Show($"API Error: {response.StatusCode}\n\nResponse:\n{responseBody}\n\nPlease check:\n1. Your RapidAPI key is correct\n2. You have credits available\n3. You subscribed to the FREE plan on RapidAPI");
                        return;
                    }

                    // Parse response
                    JObject responseJson = JObject.Parse(responseBody);

                    // Get the base64 image from results
                    var imageBase64 = responseJson["results"]?[0]?["entities"]?[0]?["image"]?.ToString();

                    if (string.IsNullOrEmpty(imageBase64))
                    {
                        UpdateStatus("Error: No image in response", "Red");
                        MessageBox.Show($"No image returned from API.\n\nResponse:\n{responseBody}");
                        return;
                    }

                    // Convert base64 to image and display
                    byte[] imageBytes = Convert.FromBase64String(imageBase64);
                    BitmapImage resultImage = ByteArrayToBitmapImage(imageBytes);

                    ResultDisplay.Source = resultImage;
                    UpdateStatus("✓ Virtual try-on completed! You can now save the result.", "Green");
                    MessageBox.Show("✓ Virtual try-on successful!\n\nCheck the Result Preview panel on the right.");
                }
            }
            catch (Exception ex)
            {
                UpdateStatus($"Error: {ex.Message}", "Red");
                MessageBox.Show($"ERROR:\n\n{ex.Message}\n\nStack trace:\n{ex.StackTrace}");
            }
        }

        private void SaveBitmapImageToFile(BitmapImage image, string filePath)
        {
            JpegBitmapEncoder encoder = new JpegBitmapEncoder();
            encoder.QualityLevel = 90;
            encoder.Frames.Add(BitmapFrame.Create(image));

            using (FileStream stream = new FileStream(filePath, FileMode.Create))
            {
                encoder.Save(stream);
            }
        }

        private BitmapImage ByteArrayToBitmapImage(byte[] imageData)
        {
            BitmapImage bitmap = new BitmapImage();
            using (MemoryStream stream = new MemoryStream(imageData))
            {
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.StreamSource = stream;
                bitmap.EndInit();
            }
            bitmap.Freeze();
            return bitmap;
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
            httpClient?.Dispose();
            base.OnClosing(e);
        }
    }
}