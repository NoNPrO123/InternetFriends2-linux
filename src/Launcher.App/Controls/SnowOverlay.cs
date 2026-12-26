using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Launcher.App.Controls;

public sealed class SnowOverlay : Control
{
    private sealed class Particle
    {
        public double X;
        public double Y;
        public double Radius;
        public double Speed;
        public double Drift;
        public double Phase;
        public int Alpha;
    }

    private readonly List<Particle> particles = new();
    private readonly Random random = new();
    private readonly DispatcherTimer timer;

    public SnowOverlay()
    {
        IsHitTestVisible = false;
        timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(35) };
        timer.Tick += (_, _) => Advance();
        timer.Start();
        AttachedToVisualTree += (_, _) => Reset();
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        Reset();
    }

    private void Reset()
    {
        if (Bounds.Width < 1 || Bounds.Height < 1)
            return;

        particles.Clear();
        for (var i = 0; i < 96; i++)
        {
            particles.Add(new Particle
            {
                X = random.NextDouble() * Bounds.Width,
                Y = random.NextDouble() * Bounds.Height,
                Radius = 1.1 + random.NextDouble() * 2.1,
                Speed = 0.55 + random.NextDouble() * 1.45,
                Drift = -0.38 + random.NextDouble() * 0.76,
                Phase = random.NextDouble() * 6.28,
                Alpha = 110 + random.Next(105)
            });
        }

        InvalidateVisual();
    }

    private void Advance()
    {
        if (Bounds.Width < 1 || Bounds.Height < 1)
            return;

        foreach (var p in particles)
        {
            p.Phase += 0.035;
            p.X += p.Drift + Math.Sin(p.Phase) * 0.28;
            p.Y += p.Speed;
            if (p.Y > Bounds.Height + 5)
            {
                p.Y = -5;
                p.X = random.NextDouble() * Bounds.Width;
            }
            if (p.X < -5)
                p.X = Bounds.Width + 5;
            if (p.X > Bounds.Width + 5)
                p.X = -5;
        }

        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        foreach (var p in particles)
        {
            var brush = new SolidColorBrush(Color.FromArgb((byte)p.Alpha, 250, 253, 255));
            context.DrawEllipse(brush, null, new Point(p.X, p.Y), p.Radius, p.Radius);
            if (p.Radius > 2.4)
            {
                var pen = new Pen(new SolidColorBrush(Color.FromArgb((byte)(p.Alpha / 2), 229, 244, 255)), 0.7);
                var r = p.Radius * 2.3;
                context.DrawLine(pen, new Point(p.X - r, p.Y), new Point(p.X + r, p.Y));
                context.DrawLine(pen, new Point(p.X, p.Y - r), new Point(p.X, p.Y + r));
            }
        }
    }
}
