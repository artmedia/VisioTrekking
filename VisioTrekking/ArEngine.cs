using System.Numerics;
using Microsoft.Maui.Graphics;

namespace VisioTrekking;

/// <summary>
/// Cuore della realtà aumentata: tiene posizione GPS e orientamento del telefono,
/// proietta il tracciato in prospettiva e lo disegna (IDrawable) sopra l'anteprima della camera.
/// Sistema di riferimento locale: x = Est, y = Nord, z = Alto (metri), origine = utente.
/// </summary>
public sealed class ArEngine : IDrawable
{
    const double Rad = Math.PI / 180;
    const float MiniSize = 104;                       // lato della minimappa (punti)
    readonly object _sync = new();

    GpxTrack? _track;
    public GpxTrack? Track { get => _track; set { _track = value; BuildMini(); } }
    public double FovDeg = 65, RadiusM = 150, TolM = 25, EyeM = 1.5, DeclinationDeg = 4;
    public bool InvertQuaternion;                     // se la linea si muove al contrario, attivalo dalle impostazioni
    public double NearDist = double.NaN, Progress, Accuracy;

    Quaternion _q = Quaternion.Identity;
    bool _hasOri, _yawOk, _hasPos;
    double _yawOff, _compass = double.NaN, _lat, _lon;
    List<Vector3[]> _runs = new();                    // tratti continui e arrotondati del tracciato, vicino all'utente
    float _nx, _ny;
    readonly List<(PointF A, PointF B, float W)> _segs = new();

    // minimappa
    PathF? _mini;
    double _mMinLon, _mMaxLat, _mCos, _mScale, _mOx, _mOy;

    public bool HasOrientation => _hasOri;

    public void ResetSensors() { lock (_sync) { _hasOri = false; _yawOk = false; _compass = double.NaN; } }

    public void OnOrientation(Quaternion q)
    {
        lock (_sync)
        {
            _q = _hasOri ? Quaternion.Slerp(_q, q, 0.4f) : q;
            _hasOri = true;
            UpdateYaw();
        }
    }

    public void OnCompass(double magneticHeading) { lock (_sync) _compass = magneticHeading; }

    // Su iOS il quaternione ha un nord arbitrario: lo ancoriamo alla bussola (solo a telefono in verticale).
    void UpdateYaw()
    {
        if (DeviceInfo.Platform != DevicePlatform.iOS || double.IsNaN(_compass)) return;
        var f = Vector3.Transform(-Vector3.UnitZ, Eff(_q));
        if (Math.Abs(f.Z) > 0.5f) return;
        double target = Norm(_compass - Math.Atan2(f.X, f.Y) / Rad);
        _yawOff = _yawOk ? _yawOff + Wrap(target - _yawOff) * 0.05 : target;
        _yawOk = true;
    }

    Quaternion Eff(Quaternion q) => InvertQuaternion ? Quaternion.Conjugate(q) : q;
    static double Norm(double a) => (a % 360 + 360) % 360;
    static double Wrap(double d) => ((d + 540) % 360 + 360) % 360 - 180;

    /// <summary>Ricalcola con l'ultima posizione nota (es. dopo aver cambiato la distanza di visualizzazione).</summary>
    public void Refresh()
    {
        double la, lo, ac; bool has;
        lock (_sync) { la = _lat; lo = _lon; ac = Accuracy; has = _hasPos; }
        if (has) SetPosition(la, lo, ac);
    }

    /// <summary>Nuova posizione dell'utente: ricalcola i tratti del tracciato e il punto più vicino.</summary>
    public void SetPosition(double lat, double lon, double accuracy)
    {
        var tr = _track; if (tr == null) return;
        var p = tr.Points; double c = Math.Cos(lat * Rad);
        var l = new Vector3[p.Count];
        for (int i = 0; i < l.Length; i++)
            l[i] = new((float)((p[i].Lon - lon) * GpxTrack.MPerDegLon * c), (float)((p[i].Lat - lat) * GpxTrack.MPerDegLat), (float)p[i].Ele);

        double best = double.MaxValue, bt = 0; int bi = 0; float bx = 0, by = 0;
        for (int i = 0; i < l.Length - 1; i++)
        {
            Vector3 a = l[i], b = l[i + 1];
            float dx = b.X - a.X, dy = b.Y - a.Y, l2 = dx * dx + dy * dy;
            float k = l2 > 0 ? Math.Clamp(-(a.X * dx + a.Y * dy) / l2, 0f, 1f) : 0;
            float px = a.X + k * dx, py = a.Y + k * dy;
            double d = Math.Sqrt(px * px + py * py);
            if (d < best) { best = d; bi = i; bt = k; bx = px; by = py; }
        }
        float refEle = (float)(p[bi].Ele + bt * (p[bi + 1].Ele - p[bi].Ele));    // quota del sentiero sotto di noi
        for (int i = 0; i < l.Length; i++) l[i].Z -= refEle;
        var runs = BuildRuns(l);

        lock (_sync)
        {
            _runs = runs; _nx = bx; _ny = by; NearDist = best; Accuracy = accuracy; _lat = lat; _lon = lon; _hasPos = true;
            Progress = tr.Cum[bi] + bt * (tr.Cum[bi + 1] - tr.Cum[bi]);
        }
    }

    /// <summary>
    /// Arrotonda il tracciato con una spline Catmull-Rom e lo campiona: fitto vicino all'utente,
    /// più rado in lontananza. Ogni "run" è un tratto continuo entro la distanza di visualizzazione.
    /// </summary>
    List<Vector3[]> BuildRuns(Vector3[] l)
    {
        var runs = new List<Vector3[]>(); var cur = new List<Vector3>();
        float r2 = (float)(RadiusM * RadiusM * 1.21);
        void Flush() { if (cur.Count > 1) runs.Add(cur.ToArray()); cur.Clear(); }
        for (int i = 0; i < l.Length - 1; i++)
        {
            Vector3 a = l[i], b = l[i + 1];
            if (a.X * a.X + a.Y * a.Y > r2 && b.X * b.X + b.Y * b.Y > r2) { Flush(); continue; }
            Vector3 p0 = l[Math.Max(i - 1, 0)], p3 = l[Math.Min(i + 2, l.Length - 1)];
            float dist = MathF.Sqrt(((a.X + b.X) / 2) * ((a.X + b.X) / 2) + ((a.Y + b.Y) / 2) * ((a.Y + b.Y) / 2));
            float step = Math.Clamp(0.05f * dist, 1.5f, 8f);
            int n = Math.Clamp((int)Math.Ceiling(Vector3.Distance(a, b) / step), 1, 200);
            //for (int k = cur.Count == 0 ? 0 : 1; k <= n; k++) cur.Add(Vector3.CatmullRom(p0, a, b, p3, (float)k / n));
            for (int k = cur.Count == 0 ? 0 : 1; k <= n; k++) cur.Add(CatmullRom(p0, a, b, p3, (float)k / n));
        }
        Flush();
        return runs;
    }

    // ---------- Minimappa ----------
    void BuildMini()
    {
        _mini = null;
        var p = _track?.Points; if (p == null || p.Count < 2) return;
        double minLon = p.Min(q => q.Lon), maxLon = p.Max(q => q.Lon), minLat = p.Min(q => q.Lat), maxLat = p.Max(q => q.Lat);
        _mCos = Math.Cos((minLat + maxLat) / 2 * Rad);
        double wm = Math.Max((maxLon - minLon) * GpxTrack.MPerDegLon * _mCos, 1), hm = Math.Max((maxLat - minLat) * GpxTrack.MPerDegLat, 1);
        const double pad = 10;
        _mScale = Math.Min((MiniSize - 2 * pad) / wm, (MiniSize - 2 * pad) / hm);
        _mMinLon = minLon; _mMaxLat = maxLat;
        _mOx = (MiniSize - wm * _mScale) / 2; _mOy = (MiniSize - hm * _mScale) / 2;
        var path = new PathF(); int step = Math.Max(1, p.Count / 400);
        for (int i = 0; i < p.Count; i += step)
        {
            var pt = Mini(p[i].Lat, p[i].Lon);
            if (i == 0) path.MoveTo(pt); else path.LineTo(pt);
        }
        path.LineTo(Mini(p[^1].Lat, p[^1].Lon));
        _mini = path;
    }

    PointF Mini(double lat, double lon) =>
        new((float)(_mOx + (lon - _mMinLon) * GpxTrack.MPerDegLon * _mCos * _mScale), (float)(_mOy + (_mMaxLat - lat) * GpxTrack.MPerDegLat * _mScale));

    void DrawMini(ICanvas c, float W, double lat, double lon, bool has)
    {
        if (_mini == null) return;
        c.SaveState();
        c.Translate(W - MiniSize - 12, 48);
        c.FillColor = Color.FromArgb("#B8141A0E"); c.FillRoundedRectangle(0, 0, MiniSize, MiniSize, 10);
        c.StrokeColor = Color.FromArgb("#E0302B"); c.StrokeSize = 2.5f; c.StrokeLineCap = LineCap.Round; c.StrokeLineJoin = LineJoin.Round;
        c.DrawPath(_mini);
        if (has)
        {
            var u = Mini(lat, lon);
            float x = Math.Clamp(u.X, 4f, MiniSize - 4f), y = Math.Clamp(u.Y, 4f, MiniSize - 4f);
            c.FillColor = Color.FromArgb("#2EA8FF"); c.StrokeColor = Colors.White; c.StrokeSize = 1.5f;
            c.FillCircle(x, y, 4.5f); c.DrawCircle(x, y, 4.5f);
        }
        c.RestoreState();
    }

    // ---------- Disegno ----------
    public void Draw(ICanvas c, RectF r)
    {
        List<Vector3[]> runs; Quaternion q; double yaw, nd, lat, lon; float nx, ny; bool hasPos, hasOri;
        lock (_sync)
        {
            runs = _runs; q = Eff(_q); yaw = _yawOff + DeclinationDeg; nd = NearDist; nx = _nx; ny = _ny;
            lat = _lat; lon = _lon; hasPos = _hasPos; hasOri = _hasOri;
        }
        if (hasOri && runs.Count > 0) DrawAr(c, r.Width, r.Height, runs, q, yaw, nd, nx, ny);
        DrawMini(c, r.Width, lat, lon, hasPos);                               // sopra a tutto
    }

    void DrawAr(ICanvas c, float W, float H, List<Vector3[]> runs, Quaternion q, double yaw, double nd, float nx, float ny)
    {
        float f = (float)(Math.Max(W, H) / 2 / Math.Tan(FovDeg * Rad / 2));      // lunghezza focale in punti
        var rz = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (float)(yaw * Rad));  // nord sensore → nord vero
        var qi = Quaternion.Conjugate(q);
        // mondo → telefono: x destra, y su, z uscente dallo schermo; la camera guarda verso -z
        Vector3 Cam(Vector3 v) { var d = Vector3.Transform(Vector3.Transform(v, rz), qi); return new(d.X, d.Y, -d.Z); }

        float eye = (float)EyeM; const float Near = 0.3f;
        _segs.Clear();
        foreach (var run in runs)
            for (int i = 0; i < run.Length - 1; i++)
            {
                var a = run[i]; var b = run[i + 1];
                var A = Cam(new(a.X, a.Y, a.Z - eye)); var B = Cam(new(b.X, b.Y, b.Z - eye));
                if (A.Z < Near && B.Z < Near) continue;                            // dietro di noi
                if (A.Z < Near) A = Vector3.Lerp(A, B, (Near - A.Z) / (B.Z - A.Z));
                else if (B.Z < Near) B = Vector3.Lerp(B, A, (Near - B.Z) / (A.Z - B.Z));
                float w = Math.Clamp(f * 0.42f / ((A.Z + B.Z) / 2), 2.5f, 48f);   // larga vicino, sottile lontano
                _segs.Add((new PointF(W / 2 + f * A.X / A.Z, H / 2 - f * A.Y / A.Z),
                           new PointF(W / 2 + f * B.X / B.Z, H / 2 - f * B.Y / B.Z), w));
            }

        c.StrokeLineCap = LineCap.Round; c.StrokeLineJoin = LineJoin.Round;
        c.StrokeColor = Color.FromRgba(255, 255, 255, 217);                       // 1° passata: bordo bianco
        foreach (var s in _segs) { c.StrokeSize = s.W + 2 * Math.Clamp(s.W * 0.2f, 1f, 3f); c.DrawLine(s.A, s.B); }
        c.StrokeColor = Color.FromArgb("#E0302B");                                // 2° passata: linea rossa
        foreach (var s in _segs) { c.StrokeSize = s.W; c.DrawLine(s.A, s.B); }

        if (!double.IsNaN(nd) && nd > TolM)                                        // freccia verso il sentiero
        {
            var fw = Vector3.Transform(-Vector3.UnitZ, q);
            double heading = Math.Atan2(fw.X, fw.Y) / Rad + yaw;
            double rel = Math.Atan2(nx, ny) / Rad - heading;
            c.SaveState();
            c.Translate(W / 2, H * 0.38f); c.Rotate((float)rel);
            var arrow = new PathF(); arrow.MoveTo(0, -48); arrow.LineTo(44, 40); arrow.LineTo(0, 22); arrow.LineTo(-44, 40); arrow.Close();
            c.FillColor = Color.FromArgb("#E0302B"); c.StrokeColor = Colors.White; c.StrokeSize = 4;
            c.FillPath(arrow); c.DrawPath(arrow);
            c.RestoreState();
            c.FontColor = Colors.White; c.FontSize = 22;
            c.DrawString($"{nd:0} m", W / 2 - 60, H * 0.38f + 62, 120, 30, HorizontalAlignment.Center, VerticalAlignment.Top);
        }
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (p2 - p0) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (3f * p1 - p0 - 3f * p2 + p3) * t3);
    }
}
