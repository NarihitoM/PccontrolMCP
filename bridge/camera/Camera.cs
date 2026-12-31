using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Windows.Devices.Enumeration;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Media.Capture;
using Windows.Media.Capture.Frames;
using Windows.Storage.Streams;

public static class PcCamera
{
    const int ASYNC_TIMEOUT_MS = 10000;
    const int FIRST_FRAME_TIMEOUT_MS = 8000;
    const int FRAME_TIMEOUT_MS = 3000;
    const int WARM_UP_MS = 1500;
    const int SAMPLE_MS = 100;
    const int GRID_WIDTH = 32;
    const int GRID_HEIGHT = 18;
    const double CELL_CHANGE = 12;
    const double BASELINE_BLEND = 0.1;
    const int HITS_NEEDED = 2;

    class Picture
    {
        public byte[] Pixels;
        public int Width;
        public int Height;
    }

    static MediaCapture capture;
    static MediaFrameReader reader;
    static double[] baseline;
    static int hits;

    public static void Register()
    {
        PcBridge.Register("list_cameras", a => PcBridge.Result("cameras", List()));
        PcBridge.Register("camera_open", Open);
        PcBridge.Register("camera_frame", Frame);
        PcBridge.Register("camera_motion", Motion);
        PcBridge.Register("camera_close", a => { Close(); return PcBridge.Result("done", true); });
    }

    static void Finish(IAsyncInfo operation)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (operation.Status == AsyncStatus.Started)
        {
            if (watch.ElapsedMilliseconds > ASYNC_TIMEOUT_MS)
            {
                operation.Cancel();
                throw new TimeoutException("The camera did not respond.");
            }
            Thread.Sleep(5);
        }
        if (operation.Status == AsyncStatus.Error) throw operation.ErrorCode;
        if (operation.Status == AsyncStatus.Canceled) throw new OperationCanceledException("The camera request was cancelled.");
    }

    static T Await<T>(IAsyncOperation<T> operation)
    {
        Finish(operation);
        return operation.GetResults();
    }

    static void Await(IAsyncAction operation)
    {
        Finish(operation);
        operation.GetResults();
    }

    static DeviceInformation[] Devices()
    {
        return Await(DeviceInformation.FindAllAsync(DeviceClass.VideoCapture)).Where(device => device.IsEnabled).ToArray();
    }

    static List<Dictionary<string, object>> List()
    {
        List<Dictionary<string, object>> cameras = new List<Dictionary<string, object>>();
        foreach (DeviceInformation device in Devices())
        {
            string side = device.EnclosureLocation == null ? "" : device.EnclosureLocation.Panel.ToString().ToLowerInvariant();
            cameras.Add(new Dictionary<string, object>
            {
                { "index", cameras.Count }, { "name", device.Name }, { "side", side == "unknown" ? "" : side },
            });
        }
        return cameras;
    }

    static void Initialize(string deviceId, MediaCaptureSharingMode sharing)
    {
        capture = new MediaCapture();
        MediaCaptureInitializationSettings settings = new MediaCaptureInitializationSettings
        {
            VideoDeviceId = deviceId,
            StreamingCaptureMode = StreamingCaptureMode.Video,
            MemoryPreference = MediaCaptureMemoryPreference.Cpu,
            SharingMode = sharing,
        };
        Await(capture.InitializeAsync(settings));

        MediaFrameSource source = capture.FrameSources.Values.FirstOrDefault(s => s.Info.SourceKind == MediaFrameSourceKind.Color);
        if (source == null) throw new NotSupportedException("This camera has no color picture.");
        reader = Await(capture.CreateFrameReaderAsync(source, "BGRA8"));
        MediaFrameReaderStartStatus status = Await(reader.StartAsync());
        if (status != MediaFrameReaderStartStatus.Success)
        {
            throw new InvalidOperationException("The camera could not start (" + status + "). Another app may be using it.");
        }
    }

    static void Start(string deviceId)
    {
        try
        {
            Initialize(deviceId, MediaCaptureSharingMode.SharedReadOnly);
        }
        catch (UnauthorizedAccessException)
        {
            throw;
        }
        catch (Exception)
        {
            Close();
            Initialize(deviceId, MediaCaptureSharingMode.ExclusiveControl);
        }
    }

    static object Open(PcArgs args)
    {
        Close();
        DeviceInformation[] devices = Devices();
        if (devices.Length == 0) throw new InvalidOperationException("No camera found. Connect a webcam and try again.");
        int index = args.Int("camera", 0);
        if (index < 0 || index >= devices.Length)
        {
            throw new ArgumentException("Camera " + index + " does not exist. Call list_cameras.");
        }

        try
        {
            Start(devices[index].Id);
            Next(FIRST_FRAME_TIMEOUT_MS);
            Thread.Sleep(WARM_UP_MS);
        }
        catch (UnauthorizedAccessException)
        {
            Close();
            throw new UnauthorizedAccessException(
                "Windows is blocking the camera. Open Settings > Privacy & security > Camera and turn on camera access and desktop app access.");
        }
        catch (Exception)
        {
            Close();
            throw;
        }
        return PcBridge.Result("name", devices[index].Name);
    }

    static void Close()
    {
        MediaFrameReader oldReader = reader;
        MediaCapture oldCapture = capture;
        reader = null;
        capture = null;
        baseline = null;
        hits = 0;
        try
        {
            if (oldReader != null) Await(oldReader.StopAsync());
        }
        finally
        {
            if (oldReader != null) oldReader.Dispose();
            if (oldCapture != null) oldCapture.Dispose();
        }
    }

    static Picture Latest()
    {
        using (MediaFrameReference frame = reader.TryAcquireLatestFrame())
        {
            if (frame == null || frame.VideoMediaFrame == null) return null;
            using (SoftwareBitmap bitmap = frame.VideoMediaFrame.SoftwareBitmap)
            {
                if (bitmap == null) return null;
                byte[] pixels = new byte[4 * bitmap.PixelWidth * bitmap.PixelHeight];
                Windows.Storage.Streams.Buffer buffer = new Windows.Storage.Streams.Buffer((uint)pixels.Length);
                bitmap.CopyToBuffer(buffer);
                using (DataReader data = DataReader.FromBuffer(buffer)) data.ReadBytes(pixels);
                return new Picture { Pixels = pixels, Width = bitmap.PixelWidth, Height = bitmap.PixelHeight };
            }
        }
    }

    static Picture Next(int timeoutMs)
    {
        if (reader == null) throw new InvalidOperationException("The camera is not open.");
        Stopwatch watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < timeoutMs)
        {
            Picture picture = Latest();
            if (picture != null) return picture;
            Thread.Sleep(15);
        }
        throw new TimeoutException("The camera sent no picture. Another app may be using it, or its privacy switch may be on.");
    }

    static double[] Grid(Picture picture)
    {
        double[] sums = new double[GRID_WIDTH * GRID_HEIGHT];
        int[] counts = new int[sums.Length];
        for (int y = 0; y < picture.Height; y += 4)
        {
            int row = y * GRID_HEIGHT / picture.Height * GRID_WIDTH;
            for (int x = 0; x < picture.Width; x += 4)
            {
                int cell = row + x * GRID_WIDTH / picture.Width;
                sums[cell] += picture.Pixels[4 * (y * picture.Width + x) + 1];
                counts[cell]++;
            }
        }
        for (int i = 0; i < sums.Length; i++) sums[i] /= Math.Max(1, counts[i]);
        return sums;
    }

    static double ChangedPercent(double[] current)
    {
        double gain = Math.Max(1, baseline.Average()) / Math.Max(1, current.Average());
        int changed = 0;
        for (int i = 0; i < current.Length; i++)
        {
            if (Math.Abs(current[i] * gain - baseline[i]) > CELL_CHANGE) changed++;
        }
        return 100.0 * changed / current.Length;
    }

    static object Motion(PcArgs args)
    {
        int threshold = args.Int("threshold", 4);
        int durationMs = args.Int("durationMs", 500);
        bool moved = false;
        Stopwatch watch = Stopwatch.StartNew();

        while (!moved && watch.ElapsedMilliseconds < durationMs)
        {
            double[] current = Grid(Next(FRAME_TIMEOUT_MS));
            if (baseline == null) baseline = current;
            hits = ChangedPercent(current) >= threshold ? hits + 1 : 0;
            moved = hits >= HITS_NEEDED;
            for (int i = 0; i < baseline.Length; i++) baseline[i] += (current[i] - baseline[i]) * BASELINE_BLEND;
            if (!moved) Thread.Sleep(SAMPLE_MS);
        }
        return PcBridge.Result("moved", moved);
    }

    static object Frame(PcArgs args)
    {
        Picture picture = Next(FRAME_TIMEOUT_MS);
        using (Bitmap image = new Bitmap(picture.Width, picture.Height, PixelFormat.Format32bppRgb))
        {
            BitmapData data = image.LockBits(new Rectangle(0, 0, image.Width, image.Height), ImageLockMode.WriteOnly, image.PixelFormat);
            Marshal.Copy(picture.Pixels, 0, data.Scan0, picture.Pixels.Length);
            image.UnlockBits(data);

            Dictionary<string, object> result = PcScreen.EncodeCapture(image, 0, 0, args.Int("maxSide", 1280), args.Int("maxBase64", 700 * 1024));
            result["brightness"] = Grid(picture).Average();
            return result;
        }
    }
}
