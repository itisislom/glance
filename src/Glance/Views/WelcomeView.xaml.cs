using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Glance.Helpers;

namespace Glance.Views;

/// <summary>
/// Minimalist welcome screen: globe → G → Glance → Get Started.
/// All elements in a single StackPanel to avoid overlap issues.
/// </summary>
public partial class WelcomeView : Window
{
    private readonly Random _random = new();

    public WelcomeView()
    {
        InitializeComponent();
        Loaded += WelcomeView_Loaded;
    }

    private void WelcomeView_Loaded(object sender, RoutedEventArgs e)
    {
        CreateStars();
        RunAnimation();
    }

    // ═══════════════════════════════════════════════════════════
    // Stars — subtle background twinkle
    // ═══════════════════════════════════════════════════════════

    private void CreateStars()
    {
        double w = ActualWidth > 0 ? ActualWidth : SystemParameters.PrimaryScreenWidth;
        double h = ActualHeight > 0 ? ActualHeight : SystemParameters.PrimaryScreenHeight;

        var sb = new Storyboard();

        // Fade canvas in
        var canvasFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(2))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(canvasFade, StarCanvas);
        Storyboard.SetTargetProperty(canvasFade, new PropertyPath(OpacityProperty));
        sb.Children.Add(canvasFade);

        for (int i = 0; i < 40; i++)
        {
            double size = _random.NextDouble() * 2 + 0.5;
            var star = new Ellipse
            {
                Width = size,
                Height = size,
                Fill = new SolidColorBrush(Color.FromArgb(
                    (byte)_random.Next(60, 150), 180, 190, 230)),
                Opacity = 0
            };

            Canvas.SetLeft(star, _random.NextDouble() * w);
            Canvas.SetTop(star, _random.NextDouble() * h);
            StarCanvas.Children.Add(star);

            // Twinkle
            var twinkle = new DoubleAnimation(
                0, _random.NextDouble() * 0.5 + 0.2,
                TimeSpan.FromSeconds(_random.NextDouble() * 2 + 2))
            {
                BeginTime = TimeSpan.FromSeconds(_random.NextDouble() * 3),
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
            };
            Storyboard.SetTarget(twinkle, star);
            Storyboard.SetTargetProperty(twinkle, new PropertyPath(OpacityProperty));
            sb.Children.Add(twinkle);
        }

        sb.Begin(this);
    }

    // ═══════════════════════════════════════════════════════════
    // Main animation sequence
    // ═══════════════════════════════════════════════════════════

    private void RunAnimation()
    {
        var sb = new Storyboard();

        // ── Phase 1 (0–1.5s): Globe fades in with scale ──

        Anim(sb, AmbientGlow, OpacityProperty, 0, 0.6, 0, 1.2);
        Anim(sb, Globe, OpacityProperty, 0, 1, 0, 0.8);
        Named(sb, "GlobeScale", ScaleTransform.ScaleXProperty, 0.5, 1.0, 0, 1.0,
            new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 6 });
        Named(sb, "GlobeScale", ScaleTransform.ScaleYProperty, 0.5, 1.0, 0, 1.0,
            new ElasticEase { EasingMode = EasingMode.EaseOut, Oscillations = 1, Springiness = 6 });

        // ── Phase 2 (1.5–2.5s): Globe fades out, "G" appears ──
        //    The "G" starts scaled up (1.6x) and translated up (-60),
        //    positioned over where the globe was.

        Anim(sb, Globe, OpacityProperty, 1, 0, 1.5, 0.6);
        Named(sb, "GlobeScale", ScaleTransform.ScaleXProperty, 1.0, 0.6, 1.5, 0.6);
        Named(sb, "GlobeScale", ScaleTransform.ScaleYProperty, 1.0, 0.6, 1.5, 0.6);

        // G appears (starts big + above, over globe position)
        Anim(sb, Letter_G, OpacityProperty, 0, 1, 1.8, 0.6);

        // ── Phase 3 (2.5–3.5s): G shrinks to normal size + moves down into line ──

        Named(sb, "GLetterScale", ScaleTransform.ScaleXProperty, 1.6, 1.0, 2.5, 0.7,
            new CubicEase { EasingMode = EasingMode.EaseInOut });
        Named(sb, "GLetterScale", ScaleTransform.ScaleYProperty, 1.6, 1.0, 2.5, 0.7,
            new CubicEase { EasingMode = EasingMode.EaseInOut });
        Named(sb, "GLetterTranslate", TranslateTransform.YProperty, -60, 0, 2.5, 0.7,
            new CubicEase { EasingMode = EasingMode.EaseInOut });
        Named(sb, "GLetterTranslate", TranslateTransform.XProperty, 0, 0, 2.5, 0.7);

        // Ambient glow softens
        Anim(sb, AmbientGlow, OpacityProperty, 0.6, 0.3, 2.5, 1.0);

        // Letters "l", "a", "n", "c", "e" appear staggered
        TextBlock[] letters = [Letter_l, Letter_a, Letter_n, Letter_c, Letter_e];
        for (int i = 0; i < letters.Length; i++)
        {
            double delay = 2.9 + i * 0.08;
            Anim(sb, letters[i], OpacityProperty, 0, 1, delay, 0.35);

            var slideUp = new DoubleAnimation(8, 0, TimeSpan.FromSeconds(0.35))
            {
                BeginTime = TimeSpan.FromSeconds(delay),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(slideUp, letters[i]);
            Storyboard.SetTargetProperty(slideUp,
                new PropertyPath("(TextBlock.RenderTransform).(TranslateTransform.Y)"));
            sb.Children.Add(slideUp);
        }

        // ── Phase 4 (3.5–4s): Subtitle + button ──

        Anim(sb, Subtitle, OpacityProperty, 0, 1, 3.5, 0.5);
        Named(sb, "SubtitleTranslate", TranslateTransform.YProperty, 12, 0, 3.5, 0.5);

        Anim(sb, GetStartedButton, OpacityProperty, 0, 1, 3.8, 0.5);
        Named(sb, "ButtonTranslate", TranslateTransform.YProperty, 20, 0, 3.8, 0.5);

        sb.Begin(this);
    }

    // ═══════════════════════════════════════════════════════════
    // Helpers
    // ═══════════════════════════════════════════════════════════

    private static void Anim(Storyboard sb, DependencyObject target,
        DependencyProperty prop, double from, double to,
        double delay, double dur, IEasingFunction? ease = null)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(dur))
        {
            BeginTime = TimeSpan.FromSeconds(delay),
            EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(a, target);
        Storyboard.SetTargetProperty(a, new PropertyPath(prop));
        sb.Children.Add(a);
    }

    private static void Named(Storyboard sb, string name,
        DependencyProperty prop, double from, double to,
        double delay, double dur, IEasingFunction? ease = null)
    {
        var a = new DoubleAnimation(from, to, TimeSpan.FromSeconds(dur))
        {
            BeginTime = TimeSpan.FromSeconds(delay),
            EasingFunction = ease ?? new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTargetName(a, name);
        Storyboard.SetTargetProperty(a, new PropertyPath(prop));
        sb.Children.Add(a);
    }

    // ═══════════════════════════════════════════════════════════
    // Get Started
    // ═══════════════════════════════════════════════════════════

    private void GetStartedButton_Click(object sender, RoutedEventArgs e)
    {
        FirstRunHelper.MarkFirstRunComplete();

        var fadeOut = new DoubleAnimation(1, 0, TimeSpan.FromSeconds(0.4))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn }
        };
        fadeOut.Completed += (_, _) =>
        {
            new MainWindow().Show();
            Close();
        };
        BeginAnimation(OpacityProperty, fadeOut);
    }
}
