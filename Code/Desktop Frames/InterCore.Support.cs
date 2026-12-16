using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Desktop_Frames
{
    public static partial class InterCore
    {
        private static void AddRadialParticles(Canvas canvas, double centerX, double centerY, Color[] colors, Random random)
        {
            var particleCount = 60 + random.Next(40);
            for (int i = 0; i < particleCount; i++)
            {
                var angle = (2 * Math.PI * i) / particleCount + random.NextDouble() * 0.5;
                var velocity = 80 + random.Next(120);
                var size = 3 + random.Next(5);

                var particle = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = new SolidColorBrush(colors[random.Next(colors.Length)]),
                    Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = size * 2, ShadowDepth = 0 }
                };

                Canvas.SetLeft(particle, centerX);
                Canvas.SetTop(particle, centerY);
                canvas.Children.Add(particle);

                var endX = centerX + Math.Cos(angle) * velocity;
                var endY = centerY + Math.Sin(angle) * velocity;

                var moveXAnimation = new DoubleAnimation(centerX, endX, TimeSpan.FromSeconds(2.5)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
                var moveYAnimation = new DoubleAnimation(centerY, endY + 100, TimeSpan.FromSeconds(2.5)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                var fadeAnimation = new DoubleAnimation(1.0, 0, TimeSpan.FromSeconds(2.5)) { BeginTime = TimeSpan.FromSeconds(0.3) };

                particle.BeginAnimation(Canvas.LeftProperty, moveXAnimation);
                particle.BeginAnimation(Canvas.TopProperty, moveYAnimation);
                particle.BeginAnimation(UIElement.OpacityProperty, fadeAnimation);

                var removeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                removeTimer.Tick += (s, e) => { canvas.Children.Remove(particle); ((DispatcherTimer)s).Stop(); };
                removeTimer.Start();
            }
        }

        private static void AddRingParticles(Canvas canvas, double centerX, double centerY, Color[] colors, Random random)
        {
            var particleCount = 36;
            var radius = 120 + random.Next(80);

            for (int i = 0; i < particleCount; i++)
            {
                var angle = (2 * Math.PI * i) / particleCount;
                var size = 4 + random.Next(3);

                var particle = new Ellipse
                {
                    Width = size,
                    Height = size,
                    Fill = new SolidColorBrush(colors[random.Next(colors.Length)]),
                    Effect = new DropShadowEffect { Color = Colors.White, BlurRadius = 10, ShadowDepth = 0 }
                };

                Canvas.SetLeft(particle, centerX);
                Canvas.SetTop(particle, centerY);
                canvas.Children.Add(particle);

                var endX = centerX + Math.Cos(angle) * radius;
                var endY = centerY + Math.Sin(angle) * radius;

                var moveXAnimation = new DoubleAnimation(centerX, endX, TimeSpan.FromSeconds(1.5));
                var moveYAnimation = new DoubleAnimation(centerY, endY + 50, TimeSpan.FromSeconds(2.0));
                var fadeAnimation = new DoubleAnimation(1.0, 0, TimeSpan.FromSeconds(2.0)) { BeginTime = TimeSpan.FromSeconds(0.5) };

                particle.BeginAnimation(Canvas.LeftProperty, moveXAnimation);
                particle.BeginAnimation(Canvas.TopProperty, moveYAnimation);
                particle.BeginAnimation(UIElement.OpacityProperty, fadeAnimation);

                var removeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                removeTimer.Tick += (s, e) => { canvas.Children.Remove(particle); ((DispatcherTimer)s).Stop(); };
                removeTimer.Start();
            }
        }

        private static void AddStreamParticles(Canvas canvas, double centerX, double centerY, Color[] colors, Random random)
        {
            var streamCount = 12 + random.Next(8);
            for (int stream = 0; stream < streamCount; stream++)
            {
                var angle = (2 * Math.PI * stream) / streamCount;
                var particlesPerStream = 15 + random.Next(10);

                for (int i = 0; i < particlesPerStream; i++)
                {
                    var delay = i * 0.05;
                    var distance = (i + 1) * (20 + random.Next(15));

                    var delayTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(delay) };
                    delayTimer.Tick += (s, e) =>
                    {
                        var particle = new Ellipse
                        {
                            Width = 3,
                            Height = 3,
                            Fill = new SolidColorBrush(colors[random.Next(colors.Length)]),
                            Effect = new DropShadowEffect { Color = Colors.Gold, BlurRadius = 6, ShadowDepth = 0 }
                        };

                        Canvas.SetLeft(particle, centerX);
                        Canvas.SetTop(particle, centerY);
                        canvas.Children.Add(particle);

                        var endX = centerX + Math.Cos(angle) * distance;
                        var endY = centerY + Math.Sin(angle) * distance + distance * 0.8;

                        var moveXAnimation = new DoubleAnimation(centerX, endX, TimeSpan.FromSeconds(3.0));
                        var moveYAnimation = new DoubleAnimation(centerY, endY, TimeSpan.FromSeconds(3.0)) { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn } };
                        var fadeAnimation = new DoubleAnimation(1.0, 0, TimeSpan.FromSeconds(2.5)) { BeginTime = TimeSpan.FromSeconds(0.5) };

                        particle.BeginAnimation(Canvas.LeftProperty, moveXAnimation);
                        particle.BeginAnimation(Canvas.TopProperty, moveYAnimation);
                        particle.BeginAnimation(UIElement.OpacityProperty, fadeAnimation);

                        var removeTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3.5) };
                        removeTimer.Tick += (s2, e2) => { canvas.Children.Remove(particle); ((DispatcherTimer)s2).Stop(); };
                        removeTimer.Start();

                        ((DispatcherTimer)s).Stop();
                    };
                    delayTimer.Start();
                }
            }
        }
    }
}
