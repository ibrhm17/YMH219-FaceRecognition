using OpenCvSharp;
using OpenCvSharp.Extensions;
using DrawingSize = System.Drawing.Size;

namespace FaceRecognition;

internal sealed class MainForm : Form
{
    private static readonly Color Ink = Color.FromArgb(21, 39, 55);
    private static readonly Color Muted = Color.FromArgb(72, 92, 112);
    private static readonly Color Accent = Color.FromArgb(14, 103, 92);
    private static readonly Color Background = Color.FromArgb(238, 243, 247);
    private static readonly Color Error = Color.FromArgb(150, 38, 32);
    private static readonly Scalar BoxColor = new(68, 241, 145);

    private readonly PictureBox preview = new()
    {
        Dock = DockStyle.Fill,
        SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Ink,
        AccessibleName = "Yüzlerin işaretlendiği görüntü"
    };

    private readonly Label placeholder = new()
    {
        Dock = DockStyle.Fill,
        Text = "Bir görüntü seçin veya kamerayı başlatın.",
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Color.FromArgb(207, 224, 237),
        BackColor = Ink
    };

    private readonly Label sourceLabel = CreateLabel("Görüntü", 10, Muted);
    private readonly Label modelLabel = CreateLabel("Örnekler yükleniyor…", 10, Muted);
    private readonly Label resultsLabel = CreateLabel("Yüzler", 13, Ink, bold: true);
    private readonly Label statusLabel = CreateLabel("Uygulama açılıyor…", 10, Muted);
    private readonly ListBox resultsList = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = Padding.Empty,
        HorizontalScrollbar = true,
        IntegralHeight = false,
        AccessibleName = "Algılanan yüzler ve tahminler"
    };

    private readonly Button openButton = CreateButton("Görüntü seç", primary: true);
    private readonly Button startCameraButton = CreateButton("Kamerayı başlat");
    private readonly Button stopCameraButton = CreateButton("Durdur");
    private readonly Button sampleFolderButton = CreateButton("Örnek klasörü seç");
    private readonly Button demoAButton = CreateButton("Örnek A");
    private readonly Button demoBButton = CreateButton("Örnek B");
    private FaceService? faceService;
    private CancellationTokenSource? cameraCancellation;
    private bool busy;
    private bool closeRequested;

    private static string DemoDirectory => Path.Combine(AppContext.BaseDirectory, "demo");

    public MainForm()
    {
        Text = "YMH219 FaceRecognition";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new DrawingSize(1040, 628);
        MinimumSize = new DrawingSize(900, 550);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        BackColor = Background;

        var page = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 15, 20, 14),
            ColumnCount = 2,
            RowCount = 3
        };
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 370));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 63));
        page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        page.RowStyles.Add(new RowStyle(SizeType.Absolute, 49));

        var title = new Label
        {
            Text = "Yüz algılama ve tanıma",
            Font = new Font("Segoe UI", 23, FontStyle.Bold),
            ForeColor = Ink,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Margin = new Padding(0, 0, 0, 9)
        };
        page.Controls.Add(title, 0, 0);
        page.SetColumnSpan(title, 2);

        page.Controls.Add(CreatePreviewPanel(), 0, 1);
        page.Controls.Add(CreateControlsPanel(), 1, 1);
        statusLabel.Dock = DockStyle.Fill;
        statusLabel.AutoSize = false;
        statusLabel.Margin = new Padding(2, 8, 0, 0);
        statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        page.Controls.Add(statusLabel, 0, 2);
        page.SetColumnSpan(statusLabel, 2);
        Controls.Add(page);

        Shown += async (_, _) => await InitializeAsync();
        openButton.Click += async (_, _) => await SelectImageAsync();
        startCameraButton.Click += async (_, _) => await StartCameraAsync();
        stopCameraButton.Click += (_, _) => StopCamera();
        sampleFolderButton.Click += async (_, _) => await ChooseSamplesAsync();
        demoAButton.Click += async (_, _) => await ShowFileAsync(Path.Combine(DemoDirectory, "test", "Ornek-A.jpg"));
        demoBButton.Click += async (_, _) => await ShowFileAsync(Path.Combine(DemoDirectory, "test", "Ornek-B.jpg"));
        UpdateControls();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (busy)
        {
            closeRequested = true;
            cameraCancellation?.Cancel();
            SetStatus("Devam eden işlem sonlandırılıyor…");
            UpdateControls();
            e.Cancel = true;
        }

        base.OnFormClosing(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            preview.Image?.Dispose();
            faceService?.Dispose();
        }

        base.Dispose(disposing);
    }

    private TableLayoutPanel CreatePreviewPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(0, 0, 8, 0),
            Padding = new Padding(13),
            ColumnCount = 1,
            RowCount = 2
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var canvas = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        canvas.Controls.Add(preview);
        canvas.Controls.Add(placeholder);
        placeholder.BringToFront();
        panel.Controls.Add(sourceLabel, 0, 0);
        panel.Controls.Add(canvas, 0, 1);
        return panel;
    }

    private TableLayoutPanel CreateControlsPanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.White,
            Margin = new Padding(8, 0, 0, 0),
            Padding = new Padding(14, 11, 14, 10),
            ColumnCount = 1,
            RowCount = 10
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));

        panel.Controls.Add(CreateLabel("Görüntü kaynağı", 13, Ink, bold: true), 0, 0);
        panel.Controls.Add(CreateButtonRow(openButton, startCameraButton, stopCameraButton), 0, 1);
        panel.Controls.Add(CreateLabel("Yerel örnekler", 13, Ink, bold: true), 0, 2);
        panel.Controls.Add(modelLabel, 0, 3);
        panel.Controls.Add(CreateButtonRow(sampleFolderButton), 0, 4);
        panel.Controls.Add(CreateLabel("Demo görüntüleri", 10, Muted), 0, 5);
        panel.Controls.Add(CreateButtonRow(demoAButton, demoBButton), 0, 6);
        panel.Controls.Add(resultsLabel, 0, 7);
        panel.Controls.Add(resultsList, 0, 8);
        var distanceHint = CreateLabel("Eşleşme mesafesi düştükçe benzerlik artar.", 9, Muted);
        distanceHint.Margin = new Padding(0, 7, 0, 0);
        panel.Controls.Add(distanceHint, 0, 9);
        return panel;
    }

    private static Label CreateLabel(string text, float size, Color color, bool bold = false)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Margin = Padding.Empty,
            ForeColor = color,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
        };
    }

    private static Button CreateButton(string text, bool primary = false)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            MinimumSize = new DrawingSize(0, 32),
            Margin = new Padding(0, 0, 6, 0),
            Padding = new Padding(5, 0, 5, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Accent : Background,
            ForeColor = primary ? Color.White : Ink
        };
        button.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(206, 218, 229);
        return button;
    }

    private static FlowLayoutPanel CreateButtonRow(params Button[] buttons)
    {
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            Margin = Padding.Empty,
            WrapContents = false
        };
        row.Controls.AddRange(buttons);
        return row;
    }

    private async Task InitializeAsync()
    {
        await RunAsync("Yüz algılama modeli yükleniyor…", async () =>
        {
            string cascadePath = Path.Combine(AppContext.BaseDirectory, "assets", "haarcascade_frontalface_default.xml");
            faceService = await Task.Run(() => new FaceService(cascadePath));

            modelLabel.Text = "Eğitim örneği yüklenmedi.";
            string samplePath = Path.Combine(DemoDirectory, "samples");
            if (!Directory.Exists(samplePath))
            {
                SetStatus("Yüz algılama hazır. Tanıma için bir örnek klasörü seçin.");
                return;
            }

            await TrainAsync(samplePath, "Demo");
            SetStatus("Hazır. Bir demo görüntüsü veya kendi dosyanızı açabilirsiniz.");
        });

        if (!IsDisposed && faceService is null)
        {
            modelLabel.Text = "Algılama modeli yüklenemedi.";
        }
    }

    private async Task ChooseSamplesAsync()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Her yüz etiketi için bir alt klasör içeren örnek klasörünü seçin.",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        await RunAsync("Yerel örnekler işleniyor…", async () =>
        {
            await TrainAsync(dialog.SelectedPath, "Yerel");
            ClearPreview();
            SetStatus("Örnekler yüklendi. Tanımayı denemek için bir görüntü açın.");
        });
    }

    private async Task TrainAsync(string samplePath, string source)
    {
        int count = await Task.Run(() => faceService!.Train(samplePath));
        modelLabel.Text = $"{source} · {count} eğitim görüntüsü";
    }

    private async Task SelectImageAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Görüntü seç",
            Filter = "Görüntüler|*.jpg;*.jpeg;*.png;*.bmp;*.webp|Tüm dosyalar|*.*"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            await ShowFileAsync(dialog.FileName);
        }
    }

    private async Task ShowFileAsync(string path)
    {
        await RunAsync("Görüntü inceleniyor…", async () =>
        {
            var result = await Task.Run(() =>
            {
                using var image = Cv2.ImDecode(File.ReadAllBytes(path), ImreadModes.Color);
                if (image.Empty())
                {
                    throw new InvalidOperationException("Dosya okunabilir bir görüntü içermiyor.");
                }

                return AnalyzeFrame(image);
            });

            Present(result.Image, result.Matches, Path.GetFileName(path));
            SetStatus(result.Matches.Count == 0
                ? "Bu görüntüde yüz bulunamadı."
                : $"Görüntü incelendi. {result.Matches.Count} yüz bulundu.");
        });
    }

    private async Task StartCameraAsync()
    {
        using var cancellation = new CancellationTokenSource();
        cameraCancellation = cancellation;
        var token = cancellation.Token;

        await RunAsync("Kamera açılıyor…", async () =>
        {
            try
            {
                await Task.Run(() => CaptureCamera(token));
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // Durdur işlemi, bekleyen kare işlendikten sonra kamerayı bırakır.
            }
            finally
            {
                cameraCancellation = null;
            }

            if (!closeRequested)
            {
                SetStatus("Kamera durduruldu.");
            }
        });
    }

    private void CaptureCamera(CancellationToken token)
    {
        // DirectShow requires opening, reading and disposing the capture on one thread.
        using var capture = OpenCamera();
        token.ThrowIfCancellationRequested();
        Invoke((Action)(() =>
        {
            if (!token.IsCancellationRequested)
            {
                SetStatus("Kamera açık. Durdur ile akışı kapatabilirsiniz.");
            }
        }));

        using var frame = new Mat();
        while (!token.IsCancellationRequested)
        {
            if (!capture.Read(frame) || frame.Empty())
            {
                throw new InvalidOperationException("Kameradan görüntü alınamadı.");
            }

            var result = AnalyzeFrame(frame);
            bool displayed = false;
            try
            {
                Invoke((Action)(() =>
                {
                    if (!token.IsCancellationRequested)
                    {
                        Present(result.Image, result.Matches, "Kamera");
                        displayed = true;
                    }
                }));
            }
            finally
            {
                if (!displayed)
                {
                    result.Image.Dispose();
                }
            }

            token.WaitHandle.WaitOne(70);
        }
    }

    private static VideoCapture OpenCamera()
    {
        var capture = new VideoCapture();
        try
        {
            if (!capture.Open(0, VideoCaptureAPIs.DSHOW) && !capture.Open(0, VideoCaptureAPIs.ANY))
            {
                throw new InvalidOperationException(
                    "Kamera açılamadı. Bağlantıyı ve Windows kamera izinlerini kontrol edin.");
            }

            return capture;
        }
        catch
        {
            capture.Dispose();
            throw;
        }
    }

    private void StopCamera()
    {
        cameraCancellation?.Cancel();
        SetStatus("Kamera durduruluyor…");
        UpdateControls();
    }

    private (Bitmap Image, IReadOnlyList<FaceMatch> Matches) AnalyzeFrame(Mat frame)
    {
        var matches = faceService!.Analyze(frame);
        int stroke = Math.Max(2, frame.Width / 320);

        for (int i = 0; i < matches.Count; i++)
        {
            var bounds = matches[i].Bounds;
            Cv2.Rectangle(frame, bounds, BoxColor, stroke);
            var point = new OpenCvSharp.Point(bounds.X + 5, bounds.Y + 23);
            string number = (i + 1).ToString();
            Cv2.PutText(frame, number, point, HersheyFonts.HersheySimplex, 0.68, Scalar.Black, 4);
            Cv2.PutText(frame, number, point, HersheyFonts.HersheySimplex, 0.68, BoxColor, 2);
        }

        return (BitmapConverter.ToBitmap(frame), matches);
    }

    private void Present(Bitmap image, IReadOnlyList<FaceMatch> matches, string source)
    {
        var previous = preview.Image;
        preview.Image = image;
        previous?.Dispose();
        placeholder.Visible = false;
        sourceLabel.Text = source;
        resultsLabel.Text = $"Yüzler ({matches.Count})";

        resultsList.BeginUpdate();
        try
        {
            resultsList.Items.Clear();
            for (int i = 0; i < matches.Count; i++)
            {
                var match = matches[i];
                string distance = match.Distance is double value ? $"  ·  Mesafe {value:0.0}" : "";
                resultsList.Items.Add($"{i + 1}. {match.Label}{distance}");
            }
        }
        finally
        {
            resultsList.EndUpdate();
        }
    }

    private void ClearPreview()
    {
        var previous = preview.Image;
        preview.Image = null;
        previous?.Dispose();
        placeholder.Visible = true;
        sourceLabel.Text = "Görüntü";
        resultsLabel.Text = "Yüzler";
        resultsList.Items.Clear();
    }

    private async Task RunAsync(string progress, Func<Task> action)
    {
        busy = true;
        SetStatus(progress);
        UpdateControls();

        try
        {
            await action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or InvalidDataException or OpenCVException or
            OpenCvSharpException or DllNotFoundException or BadImageFormatException or TypeInitializationException)
        {
            string message = ex switch
            {
                DllNotFoundException or BadImageFormatException or TypeInitializationException =>
                    "OpenCV başlatılamadı. Windows x64 ve proje NuGet paketlerini kontrol edin.",
                OpenCVException or OpenCvSharpException => "OpenCV işlemi tamamlanamadı. Görüntüyü ve modeli kontrol edin.",
                _ => ex.Message
            };
            SetStatus(message, error: true);
        }
        finally
        {
            busy = false;
            UpdateControls();
            if (closeRequested)
            {
                Close();
            }
        }
    }

    private void SetStatus(string value, bool error = false)
    {
        statusLabel.Text = value;
        statusLabel.ForeColor = error ? Error : Muted;
    }

    private void UpdateControls()
    {
        bool canStart = faceService is not null && !busy && !closeRequested;
        openButton.Enabled = canStart;
        startCameraButton.Enabled = canStart;
        sampleFolderButton.Enabled = canStart;
        demoAButton.Enabled = canStart;
        demoBButton.Enabled = canStart;
        stopCameraButton.Enabled = !closeRequested && cameraCancellation is { IsCancellationRequested: false };
    }
}
