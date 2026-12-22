using Microsoft.Xna.Framework;

namespace GolfBrandSim.Game.UI;

/// <summary>
/// Game-feel effects shared by every screen: particle bursts, confetti, screen shake, flashes, floating numbers,
/// big announcement banners and smoothly counting numbers. Screens fire effects; the game updates and draws them on
/// top of everything. "Reduced" mode (Options) drops shake and flashes and thins the particles.
/// </summary>
public sealed class Fx
{
    private struct Particle
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public Color Color;
        public float Life;
        public float MaxLife;
        public float Size;
        public float Gravity;
        public float Angle;
        public float Spin;
        public bool Confetti;
    }

    private sealed class FloatingText
    {
        public required string Text;
        public Vector2 Position;
        public Color Color;
        public float Life;
        public float MaxLife;
        public float Scale;
    }

    private sealed class Banner
    {
        public required string Text;
        public string? Sub;
        public Color Color;
        public float Age;
        public float Duration;
    }

    private const int MaxParticles = 3000;

    private static readonly Color[] ConfettiColors =
    [
        new(255, 92, 92), new(255, 196, 60), new(96, 220, 120), new(80, 170, 255), new(200, 110, 255), new(255, 255, 255)
    ];

    private readonly List<Particle> _particles = [];
    private readonly List<FloatingText> _floaters = [];
    private readonly Queue<Banner> _banners = new();
    private readonly Dictionary<string, (float Value, float Target)> _counters = [];
    private readonly Random _random = new();
    private float _shake;
    private Vector2 _shakeOffset;
    private Color _flashColor;
    private float _flash;

    public static Fx Instance { get; } = new();

    /// <summary>Tones effects down: no shake or flashes, fewer particles.</summary>
    public bool Reduced { get; set; }

    /// <summary>Seconds since the game started (for pulses and shimmer).</summary>
    public float Time { get; private set; }

    /// <summary>Length of the latest frame, in seconds.</summary>
    public float Delta { get; private set; }

    /// <summary>Offset for the sprite batch while the screen shakes.</summary>
    public Matrix Transform => Matrix.CreateTranslation(_shakeOffset.X, _shakeOffset.Y, 0);

    /// <summary>0..1 sine wave for pulsing glows.</summary>
    public float Pulse(float speed = 4f, float phase = 0f) => 0.5f + 0.5f * MathF.Sin(Time * speed + phase);

    public float Random(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    public void Update(float seconds)
    {
        Delta = Math.Clamp(seconds, 0, 0.1f);
        Time += Delta;

        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Life -= Delta;
            if (p.Life <= 0)
            {
                _particles.RemoveAt(i);
                continue;
            }

            p.Velocity.Y += p.Gravity * Delta;
            if (p.Confetti)
            {
                // Confetti flutters: air drag and a side-to-side wobble.
                p.Velocity *= 1 - 1.6f * Delta;
                p.Velocity.X += MathF.Sin(Time * 6 + p.Spin * 10) * 40 * Delta;
            }
            else
            {
                p.Velocity *= 1 - 1.2f * Delta;
            }

            p.Position += p.Velocity * Delta;
            p.Angle += p.Spin * Delta;
            _particles[i] = p;
        }

        for (var i = _floaters.Count - 1; i >= 0; i--)
        {
            var f = _floaters[i];
            f.Life -= Delta;
            f.Position.Y -= 50 * Delta;
            if (f.Life <= 0) _floaters.RemoveAt(i);
        }

        if (_banners.TryPeek(out var banner))
        {
            banner.Age += Delta;
            if (banner.Age >= banner.Duration) _banners.Dequeue();
        }

        foreach (var key in _counters.Keys.ToList())
        {
            var (value, target) = _counters[key];
            var next = value + (target - value) * (1 - MathF.Exp(-6 * Delta));
            if (MathF.Abs(target - next) < 1) next = target;
            _counters[key] = (next, target);
        }

        _shake = Math.Max(0, _shake - 40 * Delta);
        _shakeOffset = _shake > 0 ? new Vector2(Random(-_shake, _shake), Random(-_shake, _shake)) : Vector2.Zero;
        _flash = Math.Max(0, _flash - 2.2f * Delta);
    }

    // ---------------------------------------------------------------- emitters

    private int Count(int count) => Reduced ? Math.Max(1, count / 3) : count;

    private void Add(Particle particle)
    {
        if (_particles.Count < MaxParticles) _particles.Add(particle);
    }

    /// <summary>Sparks flying out from a point.</summary>
    public void Burst(Vector2 at, Color color, int count = 40, float speed = 320, float size = 4, float gravity = 500)
    {
        for (var i = 0; i < Count(count); i++)
        {
            var angle = Random(0, MathF.Tau);
            var velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * Random(speed * 0.3f, speed);
            var life = Random(0.5f, 1.1f);
            Add(new Particle
            {
                Position = at, Velocity = velocity, Color = Color.Lerp(color, Color.White, Random(0, 0.4f)),
                Life = life, MaxLife = life, Size = Random(size * 0.5f, size), Gravity = gravity
            });
        }
    }

    /// <summary>Confetti thrown up from the bottom corners and raining across <paramref name="area"/>.</summary>
    public void Confetti(Rectangle area, int count = 160, Color[]? colors = null)
    {
        colors ??= ConfettiColors;
        for (var i = 0; i < Count(count); i++)
        {
            var fromLeft = i % 2 == 0;
            var start = new Vector2(fromLeft ? area.X : area.Right, area.Bottom);
            var velocity = new Vector2((fromLeft ? 1 : -1) * Random(150, 650), -Random(500, 1000));
            var life = Random(2.2f, 3.4f);
            Add(new Particle
            {
                Position = start, Velocity = velocity, Color = colors[_random.Next(colors.Length)],
                Life = life, MaxLife = life, Size = Random(5, 9), Gravity = 520,
                Angle = Random(0, MathF.Tau), Spin = Random(-9, 9), Confetti = true
            });
        }
    }

    /// <summary>Glints that drift up inside an area.</summary>
    public void Sparkle(Rectangle area, Color color, int count = 6)
    {
        for (var i = 0; i < Count(count); i++)
        {
            var life = Random(0.5f, 1.2f);
            Add(new Particle
            {
                Position = new Vector2(Random(area.X, area.Right), Random(area.Y, area.Bottom)),
                Velocity = new Vector2(Random(-10, 10), -Random(20, 60)), Color = color,
                Life = life, MaxLife = life, Size = Random(2, 4), Gravity = 0
            });
        }
    }

    /// <summary>Text that rises and fades, like "+$12K".</summary>
    public void Float(string text, Vector2 at, Color color, float scale = 1.6f) =>
        _floaters.Add(new FloatingText { Text = text, Position = at, Color = color, Life = 1.6f, MaxLife = 1.6f, Scale = scale });

    /// <summary>A big announcement across the middle of the screen. Banners queue up and play one at a time.</summary>
    public void Announce(string text, Color color, string? sub = null, float seconds = 2.2f) =>
        _banners.Enqueue(new Banner { Text = text, Sub = sub, Color = color, Duration = seconds });

    public void Shake(float pixels)
    {
        if (!Reduced) _shake = Math.Max(_shake, pixels);
    }

    public void Flash(Color color, float strength = 0.5f)
    {
        if (Reduced) return;
        _flashColor = color;
        _flash = Math.Max(_flash, strength);
    }

    /// <summary>A number that glides to its new value instead of jumping (call each frame with the real value).</summary>
    public float Counter(string key, float target)
    {
        if (!_counters.TryGetValue(key, out var counter))
        {
            _counters[key] = (target, target);
            return target;
        }

        _counters[key] = (counter.Value, target);
        return counter.Value;
    }

    /// <summary>Whether a counter is still moving (and which way).</summary>
    public int CounterTrend(string key) =>
        _counters.TryGetValue(key, out var c) && MathF.Abs(c.Target - c.Value) >= 1 ? Math.Sign(c.Target - c.Value) : 0;

    public void Clear()
    {
        _particles.Clear();
        _floaters.Clear();
        _banners.Clear();
        _shake = 0;
        _flash = 0;
    }

    // ---------------------------------------------------------------- drawing

    public void Draw(UiContext ui)
    {
        foreach (var p in _particles)
        {
            var fade = Math.Clamp(p.Life / (p.MaxLife * 0.4f), 0, 1);
            var color = p.Color * fade;
            if (p.Confetti)
            {
                // A spinning strip: its apparent length shrinks as it turns edge-on.
                var length = p.Size * (0.4f + 0.9f * MathF.Abs(MathF.Cos(p.Angle * 1.7f)));
                var dir = new Vector2(MathF.Cos(p.Angle), MathF.Sin(p.Angle)) * length / 2;
                ui.DrawLine(p.Position - dir, p.Position + dir, color, p.Size * 0.55f);
            }
            else
            {
                var size = Math.Max(1, (int)(p.Size * (0.5f + 0.5f * fade)));
                ui.FillRectangle(new Rectangle((int)p.Position.X - size / 2, (int)p.Position.Y - size / 2, size, size), color);
            }
        }

        foreach (var f in _floaters)
        {
            var age = f.MaxLife - f.Life;
            var pop = age < 0.15f ? 0.6f + age / 0.15f * 0.6f : 1.2f - Math.Min(0.2f, (age - 0.15f) * 0.8f);
            var alpha = Math.Clamp(f.Life / 0.5f, 0, 1);
            ui.DrawTextScaled(f.Text, f.Position + new Vector2(2, 2), Color.Black * (0.6f * alpha), f.Scale * pop);
            ui.DrawTextScaled(f.Text, f.Position, f.Color * alpha, f.Scale * pop);
        }

        if (_banners.TryPeek(out var banner))
            DrawBanner(ui, banner);

        if (_flash > 0)
            ui.FillRectangle(ui.ViewportBounds, _flashColor * _flash);
    }

    private static void DrawBanner(UiContext ui, Banner banner)
    {
        var screen = ui.ViewportBounds;
        var t = banner.Age;
        var outStart = banner.Duration - 0.3f;

        // The stripe snaps open, the text punches in with an overshoot, then both slide away.
        var open = Math.Clamp(t / 0.18f, 0, 1);
        var close = t > outStart ? Math.Clamp((t - outStart) / 0.3f, 0, 1) : 0;
        var height = (int)((banner.Sub is null ? 110 : 140) * EaseOut(open) * (1 - close));
        if (height <= 2) return;

        var centreY = screen.Center.Y - 40;
        var stripe = new Rectangle(0, centreY - height / 2, screen.Width, height);
        ui.FillRectangle(stripe, Color.Black * 0.72f);
        ui.FillRectangle(new Rectangle(0, stripe.Y, screen.Width, 4), banner.Color);
        ui.FillRectangle(new Rectangle(0, stripe.Bottom - 4, screen.Width, 4), banner.Color);

        // Diagonal speed lines moving across the stripe.
        var lineShift = t * 900 % 120;
        for (var x = -120 + (int)lineShift; x < screen.Width; x += 120)
            ui.DrawLine(new Vector2(x, stripe.Bottom - 4), new Vector2(x + 40, stripe.Y + 4), banner.Color * 0.18f, 14);

        var punch = t < 0.12f ? 0.3f + t / 0.12f * 1.1f : t < 0.25f ? 1.4f - (t - 0.12f) / 0.13f * 0.4f : 1f;
        var slide = close * screen.Width;
        var textY = banner.Sub is null ? centreY : centreY - 16;
        var textScale = 1.6f * punch;
        ui.DrawTextScaled(banner.Text, new Vector2(screen.Center.X + slide + 4, textY + 4), Color.Black * 0.7f, textScale);
        ui.DrawTextScaled(banner.Text, new Vector2(screen.Center.X + slide, textY), Color.Lerp(banner.Color, Color.White, 0.35f), textScale);
        if (banner.Sub is not null)
            ui.DrawTextScaled(banner.Sub, new Vector2(screen.Center.X - slide, centreY + 36), Color.White, 0.8f);
    }

    private static float EaseOut(float x) => 1 - (1 - x) * (1 - x);
}
