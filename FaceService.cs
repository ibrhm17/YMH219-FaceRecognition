using OpenCvSharp;
using OpenCvSharp.Face;
using CvSize = OpenCvSharp.Size;

namespace FaceRecognition;

internal sealed class FaceService : IDisposable
{
    private const double AcceptanceDistance = 75.0;
    private const int MaximumDetectionSide = 960;
    private static readonly CvSize NormalizedFaceSize = new(128, 128);
    private static readonly CvSize MinimumDetectionSize = new(36, 36);
    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp"
    };

    private readonly CascadeClassifier detector;
    private LBPHFaceRecognizer? recognizer;
    private List<string> labelNames = [];
    private bool disposed;

    public FaceService(string cascadePath)
    {
        if (!File.Exists(cascadePath))
        {
            throw new FileNotFoundException("Yüz algılama model dosyası bulunamadı.", cascadePath);
        }

        string modelXml = File.ReadAllText(cascadePath);
        detector = new CascadeClassifier();
        try
        {
            // Loading the XML from memory supports Windows paths with Turkish characters.
            using var modelFile = new FileStorage(modelXml, FileStorage.Modes.Read | FileStorage.Modes.Memory);
            using var modelNode = modelFile.GetFirstTopLevelNode();
            if (!modelFile.IsOpened() || modelNode is null || !detector.Read(modelNode) || detector.Empty())
            {
                throw new InvalidDataException("Yüz algılama model dosyası okunamadı.");
            }
        }
        catch (Exception exception) when (exception is OpenCVException or OpenCvSharpException)
        {
            detector.Dispose();
            throw new InvalidDataException("Yüz algılama model dosyası geçersiz.", exception);
        }
        catch
        {
            detector.Dispose();
            throw;
        }
    }

    public int Train(string samplesDirectory)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!Directory.Exists(samplesDirectory))
        {
            throw new DirectoryNotFoundException("Örnek klasörü bulunamadı.");
        }

        var trainingFaces = new List<Mat>();
        var labelIds = new List<int>();
        var newLabelNames = new List<string>();
        try
        {
            foreach (string labelDirectory in Directory.EnumerateDirectories(samplesDirectory).Order(StringComparer.OrdinalIgnoreCase))
            {
                int labelId = newLabelNames.Count;
                int previousFaceCount = trainingFaces.Count;

                foreach (string imagePath in Directory.EnumerateFiles(labelDirectory).Order(StringComparer.OrdinalIgnoreCase))
                {
                    if (!ImageExtensions.Contains(Path.GetExtension(imagePath)))
                    {
                        continue;
                    }

                    byte[] encodedImage = File.ReadAllBytes(imagePath);
                    if (encodedImage.Length == 0)
                    {
                        continue;
                    }

                    using var image = Cv2.ImDecode(encodedImage, ImreadModes.Color);
                    if (image.Empty())
                    {
                        continue;
                    }

                    using var grayscaleImage = new Mat();
                    Cv2.CvtColor(image, grayscaleImage, ColorConversionCodes.BGR2GRAY);
                    Rect[] faces = FindFaces(grayscaleImage);
                    if (faces.Length != 1)
                    {
                        continue;
                    }

                    trainingFaces.Add(PrepareFace(grayscaleImage, faces[0]));
                    labelIds.Add(labelId);
                }

                if (trainingFaces.Count > previousFaceCount)
                {
                    newLabelNames.Add(Path.GetFileName(labelDirectory));
                }
            }

            if (trainingFaces.Count == 0)
            {
                throw new InvalidDataException(
                    "Eğitim için örnek bulunamadı. Etiket alt klasörlerine tek yüz içeren JPG, PNG veya BMP dosyaları ekleyin.");
            }

            var newRecognizer = LBPHFaceRecognizer.Create();
            try
            {
                newRecognizer.Train(trainingFaces, labelIds);
            }
            catch
            {
                newRecognizer.Dispose();
                throw;
            }

            recognizer?.Dispose();
            recognizer = newRecognizer;
            labelNames = newLabelNames;
            return trainingFaces.Count;
        }
        finally
        {
            foreach (Mat trainingFace in trainingFaces)
            {
                trainingFace.Dispose();
            }
        }
    }

    public IReadOnlyList<FaceMatch> Analyze(Mat frame)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (frame.Empty())
        {
            throw new ArgumentException("Analiz edilecek görüntü boş.", nameof(frame));
        }

        using var grayscale = new Mat();
        switch (frame.Channels())
        {
            case 1:
                frame.CopyTo(grayscale);
                break;
            case 3:
                Cv2.CvtColor(frame, grayscale, ColorConversionCodes.BGR2GRAY);
                break;
            case 4:
                Cv2.CvtColor(frame, grayscale, ColorConversionCodes.BGRA2GRAY);
                break;
            default:
                throw new ArgumentException("Görüntü renk biçimi desteklenmiyor.", nameof(frame));
        }

        var matches = new List<FaceMatch>();
        foreach (Rect bounds in FindFaces(grayscale))
        {
            if (recognizer is null)
            {
                matches.Add(new FaceMatch(bounds, "Model eğitilmedi", null));
                continue;
            }

            using var face = PrepareFace(grayscale, bounds);
            using var input = InputArray.Create(face);
            recognizer.Predict(input, out int labelId, out double distance);

            // LBPH uses histogram distance: smaller values indicate a closer match.
            bool known = labelId >= 0 && labelId < labelNames.Count && distance <= AcceptanceDistance;
            matches.Add(new FaceMatch(bounds, known ? labelNames[labelId] : "Bilinmiyor", distance));
        }

        return matches;
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        recognizer?.Dispose();
        detector.Dispose();
    }

    private Rect[] FindFaces(Mat grayscale)
    {
        using var detectionImage = new Mat();
        double scale = (double)MaximumDetectionSide / Math.Max(grayscale.Width, grayscale.Height);
        if (scale < 1)
        {
            int width = Math.Max(1, (int)Math.Round(grayscale.Width * scale));
            int height = Math.Max(1, (int)Math.Round(grayscale.Height * scale));
            Cv2.Resize(grayscale, detectionImage, new CvSize(width, height), interpolation: InterpolationFlags.Area);
        }
        else
        {
            grayscale.CopyTo(detectionImage);
        }

        Cv2.EqualizeHist(detectionImage, detectionImage);
        Rect[] faces = detector.DetectMultiScale(detectionImage, minNeighbors: 5, minSize: MinimumDetectionSize);
        if (scale >= 1)
        {
            return faces;
        }

        double scaleX = (double)grayscale.Width / detectionImage.Width;
        double scaleY = (double)grayscale.Height / detectionImage.Height;
        for (int index = 0; index < faces.Length; index++)
        {
            Rect face = faces[index];
            int left = (int)Math.Floor(face.Left * scaleX);
            int top = (int)Math.Floor(face.Top * scaleY);
            int right = Math.Min(grayscale.Width, (int)Math.Ceiling(face.Right * scaleX));
            int bottom = Math.Min(grayscale.Height, (int)Math.Ceiling(face.Bottom * scaleY));
            faces[index] = new Rect(left, top, right - left, bottom - top);
        }

        return faces;
    }

    private static Mat PrepareFace(Mat grayscale, Rect bounds)
    {
        using var region = new Mat(grayscale, bounds);
        var face = new Mat();
        try
        {
            Cv2.Resize(region, face, NormalizedFaceSize);
            Cv2.EqualizeHist(face, face);
            return face;
        }
        catch
        {
            face.Dispose();
            throw;
        }
    }
}

internal sealed record FaceMatch(Rect Bounds, string Label, double? Distance);
