using CommunityToolkit.Maui.Core;
using CommunityToolkit.Maui.Core.Primitives;

namespace VisioTrekking;

public partial class MainPage : ContentPage
{
    readonly ArEngine _ar = new();
    IDispatcherTimer? _timer;
    bool _ready, _simulate;

    static readonly FilePickerFileType GpxType = new(new Dictionary<DevicePlatform, IEnumerable<string>>
    {
        { DevicePlatform.Android, new[] { "*/*" } },
        { DevicePlatform.iOS, new[] { "public.xml", "public.data" } },
    });

    public MainPage()
    {
        InitializeComponent();
        Overlay.Drawable = _ar;
        _ready = true;
        Apply();
    }

    // ---------- GPX ----------
    async void OnPickGpx(object? s, EventArgs e)
    {
        try
        {
            var f = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Scegli un file GPX", FileTypes = GpxType });
            if (f == null) return;
            using var st = await f.OpenReadAsync();
            _ar.Track = GpxTrack.Load(st);
            InfoLabel.Text = $"{_ar.Track.Name} – {_ar.Track.Points.Count} punti, {_ar.Track.Length / 1000:0.0} km";
            StartBtn.IsEnabled = true; ErrLabel.Text = "";
        }
        catch (Exception ex) { StartBtn.IsEnabled = false; ErrLabel.Text = ex.Message; }
    }

    // ---------- Avvio / arresto ----------
    async void OnStart(object? s, EventArgs e)
    {
        ErrLabel.Text = "";
        try
        {
            if (await Permissions.RequestAsync<Permissions.Camera>() != PermissionStatus.Granted) throw new Exception("Permesso camera negato.");
            if (await Permissions.RequestAsync<Permissions.LocationWhenInUse>() != PermissionStatus.Granted) throw new Exception("Permesso posizione negato.");
            if (!OrientationSensor.Default.IsSupported) throw new Exception("Sensore di orientamento non disponibile su questo dispositivo.");

            StartView.IsVisible = false; ArView.IsVisible = true;
            try   // preferisce la camera posteriore (di solito è già quella predefinita)
            {
                var provider = IPlatformApplication.Current?.Services.GetService<ICameraProvider>();
                if (provider != null) await provider.RefreshAvailableCameras(default);
                var rear = provider?.AvailableCameras?.FirstOrDefault(c => c.Position == CameraPosition.Rear);
                if (rear != null) Camera.SelectedCamera = rear;
            }
            catch { }
            await Camera.StartCameraPreview(default);

            _ar.ResetSensors();
            OrientationSensor.Default.ReadingChanged += OnOrientation;
            OrientationSensor.Default.Start(SensorSpeed.Game);
            if (Compass.Default.IsSupported) { Compass.Default.ReadingChanged += OnCompass; Compass.Default.Start(SensorSpeed.UI); }
            Geolocation.Default.LocationChanged += OnLocation;
            await Geolocation.Default.StartListeningForegroundAsync(new GeolocationListeningRequest(GeolocationAccuracy.Best, TimeSpan.FromSeconds(1)));

            DeviceDisplay.Current.KeepScreenOn = true;
            _timer ??= CreateTimer();
            _timer.Start();
        }
        catch (Exception ex) { Stop(); ErrLabel.Text = ex.Message; }
    }

    IDispatcherTimer CreateTimer()
    {
        var t = Dispatcher.CreateTimer();
        t.Interval = TimeSpan.FromMilliseconds(40);
        t.Tick += (_, _) => { Overlay.Invalidate(); UpdateHud(); };
        return t;
    }

    void OnExit(object? s, EventArgs e) => Stop();

    void Stop()
    {
        _timer?.Stop();
        OrientationSensor.Default.ReadingChanged -= OnOrientation;
        if (OrientationSensor.Default.IsMonitoring) OrientationSensor.Default.Stop();
        Compass.Default.ReadingChanged -= OnCompass;
        if (Compass.Default.IsSupported && Compass.Default.IsMonitoring) Compass.Default.Stop();
        Geolocation.Default.LocationChanged -= OnLocation;
        try { Geolocation.Default.StopListeningForeground(); } catch { }
        try { Camera.StopCameraPreview(); } catch { }
        DeviceDisplay.Current.KeepScreenOn = false;
        ArView.IsVisible = false; StartView.IsVisible = true;
    }

    // ---------- Sensori ----------
    void OnOrientation(object? s, OrientationSensorChangedEventArgs e) => _ar.OnOrientation(e.Reading.Orientation);
    void OnCompass(object? s, CompassChangedEventArgs e) => _ar.OnCompass(e.Reading.HeadingMagneticNorth);
    void OnLocation(object? s, GeolocationLocationChangedEventArgs e)
    {
        if (_simulate) return;
        _ar.SetPosition(e.Location.Latitude, e.Location.Longitude, e.Location.Accuracy ?? 0);
    }

    // ---------- Interfaccia ----------
    void UpdateHud()
    {
        if (double.IsNaN(_ar.NearDist) || _ar.Track == null) { StatusLabel.Text = "In attesa del GPS…"; return; }
        bool on = _ar.NearDist <= _ar.TolM;
        StatusLabel.Text = on ? "Sei sul sentiero" : $"Fuori percorso: {_ar.NearDist:0} m";
        StatusLabel.TextColor = on ? Colors.LightGreen : Colors.Orange;
        double tot = _ar.Track.Length;
        DetailLabel.Text = $"{_ar.Progress / 1000:0.00} / {tot / 1000:0.00} km · mancano {(tot - _ar.Progress) / 1000:0.00} km · GPS ±{_ar.Accuracy:0} m";
    }

    void OnToggleSettings(object? s, EventArgs e) => SettingsPanel.IsVisible = !SettingsPanel.IsVisible;
    void OnSlider(object? s, ValueChangedEventArgs e) => Apply();
    void OnInvert(object? s, ToggledEventArgs e) => _ar.InvertQuaternion = e.Value;
    void OnSim(object? s, ToggledEventArgs e)
    {
        _simulate = e.Value;
        if (_simulate && _ar.Track is { } t) _ar.SetPosition(t.Points[0].Lat, t.Points[0].Lon, 0);
    }

    void Apply()
    {
        if (!_ready) return;
        _ar.FovDeg = SFov.Value; _ar.RadiusM = SRad.Value; _ar.TolM = STol.Value;
        _ar.EyeM = SEye.Value; _ar.DeclinationDeg = SDecl.Value;
        _ar.Refresh();
        SettingsLabel.Text = $"Campo visivo {SFov.Value:0}° · Raggio {SRad.Value:0} m · Soglia {STol.Value:0} m · Occhi {SEye.Value:0.0} m · Decl. {SDecl.Value:0.0}°";
    }
}
