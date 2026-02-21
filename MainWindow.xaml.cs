using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace TheBomb
{
    public enum GameState
    {
        StartScreen,
        WireSelection,
        TimingPhase,
        KeypadPhase,
        TuningPhase,
        ReroutingPhase,
        SteadyHandPhase,
        GameOver
    }

    public partial class MainWindow : Window
    {
        private GameState currentState;
        private int playerHP;
        private int currentLevel;
        private int currentTimer;
        private int playerScore;
        private int playerCurrency;
        private int wireCount;
        private int successfulDefuses;

        // --- DETAILED STATS TRACKERS ---
        private int totalDamageTaken = 0;
        private int totalDudsHit = 0;

        private int baseWireTimer = 15;
        private int baseMinigameTimer = 10;
        private int wireTries = 0;

        private DispatcherTimer countdownTimer;
        private Random rng = new Random();

        // Panic State Animation
        private bool isPanicking = false;
        private DoubleAnimation panicAnimation;

        // Minigame Variables
        private double indicatorPos;
        private double indicatorSpeed;
        private int indicatorDirection;
        private double safeZoneStart;
        private double safeZoneWidth;
        private string targetKeypadCode;
        private string currentKeypadInput;
        private double targetFreq;
        private int reroutePairsFound = 0;
        private Button firstRerouteBtn = null;
        private SolidColorBrush[] rerouteColors = {
            new SolidColorBrush(Colors.Red), new SolidColorBrush(Colors.Red),
            new SolidColorBrush(Colors.DodgerBlue), new SolidColorBrush(Colors.DodgerBlue),
            new SolidColorBrush(Colors.LimeGreen), new SolidColorBrush(Colors.LimeGreen)
        };
        private bool isHoldingSteady = false;
        private double steadyFillWidth = 0;

        // Media Players
        private MediaPlayer bgmPlayer = new MediaPlayer();
        private MediaPlayer tickPlayer = new MediaPlayer();
        private MediaPlayer wrongPlayer = new MediaPlayer();
        private MediaPlayer correctPlayer = new MediaPlayer();
        private MediaPlayer explodePlayer = new MediaPlayer();
        private MediaPlayer gameOverPlayer = new MediaPlayer();

        private SolidColorBrush[] wireColors = new SolidColorBrush[]
        {
            new SolidColorBrush(Color.FromRgb(220, 20, 60)),
            new SolidColorBrush(Color.FromRgb(34, 139, 34)),
            new SolidColorBrush(Color.FromRgb(30, 144, 255)),
            new SolidColorBrush(Color.FromRgb(255, 215, 0)),
            new SolidColorBrush(Color.FromRgb(138, 43, 226))
        };

        public MainWindow()
        {
            InitializeComponent();

            panicAnimation = new DoubleAnimation(0.2, 0.9, TimeSpan.FromMilliseconds(300));
            panicAnimation.AutoReverse = true;
            panicAnimation.RepeatBehavior = RepeatBehavior.Forever;

            SillyBackgroundVideo.Play();
            FrierenVideo.Play();

            string path = AppDomain.CurrentDomain.BaseDirectory;
            bgmPlayer.Open(new Uri(Path.Combine(path, "bgm.wav")));
            tickPlayer.Open(new Uri(Path.Combine(path, "tick.wav")));
            wrongPlayer.Open(new Uri(Path.Combine(path, "wrong.wav")));
            correctPlayer.Open(new Uri(Path.Combine(path, "correct.wav")));
            explodePlayer.Open(new Uri(Path.Combine(path, "explode.wav")));
            gameOverPlayer.Open(new Uri(Path.Combine(path, "gameover.wav")));

            bgmPlayer.MediaEnded += (s, e) => { bgmPlayer.Position = TimeSpan.Zero; bgmPlayer.Play(); };

            countdownTimer = new DispatcherTimer();
            countdownTimer.Interval = TimeSpan.FromSeconds(1);
            countdownTimer.Tick += CountdownTimer_Tick;

            ChangeGameState(GameState.StartScreen);
        }

        // ==========================================
        // DYNAMIC VOLUME CONTROL
        // ==========================================
        private void VolumeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (tickPlayer != null)
            {
                double vol = VolumeSlider.Value;
                tickPlayer.Volume = vol;
                correctPlayer.Volume = vol;
                wrongPlayer.Volume = vol;
                explodePlayer.Volume = vol;
                gameOverPlayer.Volume = vol;
                bgmPlayer.Volume = vol * 0.5; // Keeps BGM slightly in the background
            }
        }

        private void PlaySound(MediaPlayer player)
        {
            player.Position = TimeSpan.Zero;
            player.Play();
        }

        private void StopGameSounds()
        {
            tickPlayer.Stop();
            wrongPlayer.Stop();
            correctPlayer.Stop();
        }

        private void ChangeGameState(GameState newState)
        {
            CompositionTarget.Rendering -= PrecisionLoop;
            CompositionTarget.Rendering -= SteadyLoop;
            isHoldingSteady = false;

            currentState = newState;

            StartScreen.Visibility = Visibility.Collapsed;
            WireSelectionScreen.Visibility = Visibility.Collapsed;
            TimingPhaseScreen.Visibility = Visibility.Collapsed;
            KeypadPhaseScreen.Visibility = Visibility.Collapsed;
            TuningPhaseScreen.Visibility = Visibility.Collapsed;
            ReroutingPhaseScreen.Visibility = Visibility.Collapsed;
            SteadyHandPhaseScreen.Visibility = Visibility.Collapsed;
            GameOverScreen.Visibility = Visibility.Collapsed;

            if (currentState == GameState.GameOver || currentState == GameState.StartScreen)
            {
                StopPanicState();
            }

            switch (currentState)
            {
                case GameState.StartScreen:
                    StartScreen.Visibility = Visibility.Visible;
                    break;
                case GameState.WireSelection:
                    WireSelectionScreen.Visibility = Visibility.Visible;
                    SetupWirePhase();
                    break;
                case GameState.TimingPhase:
                    TimingPhaseScreen.Visibility = Visibility.Visible;
                    SetupTimingPhase();
                    break;
                case GameState.KeypadPhase:
                    KeypadPhaseScreen.Visibility = Visibility.Visible;
                    SetupKeypadPhase();
                    break;
                case GameState.TuningPhase:
                    TuningPhaseScreen.Visibility = Visibility.Visible;
                    SetupTuningPhase();
                    break;
                case GameState.ReroutingPhase:
                    ReroutingPhaseScreen.Visibility = Visibility.Visible;
                    SetupReroutingPhase();
                    break;
                case GameState.SteadyHandPhase:
                    SteadyHandPhaseScreen.Visibility = Visibility.Visible;
                    SetupSteadyHandPhase();
                    break;
                case GameState.GameOver:
                    GameOverScreen.Visibility = Visibility.Visible;

                    txtFinalStats.Text = $"HIGHEST LEVEL REACHED: {currentLevel}\n" +
                                         $"SUCCESSFUL DEFUSES: {successfulDefuses}\n" +
                                         $"DUD WIRES TRIGGERED: {totalDudsHit}\n" +
                                         $"TOTAL DAMAGE TAKEN: {totalDamageTaken} HP\n\n" +
                                         $"FINAL SCORE: {playerScore}";
                    break;
            }
        }

        private async void ModifyHP(int amount)
        {
            playerHP += amount;
            if (playerHP > 100) playerHP = 100;

            if (amount < 0)
            {
                totalDamageTaken += Math.Abs(amount);
                TriggerDamageFlash();
                IndicatorLight1.Fill = new SolidColorBrush(Colors.Red);
                IndicatorLight2.Fill = new SolidColorBrush(Colors.Red);
            }
            else if (amount > 0)
            {
                IndicatorLight1.Fill = new SolidColorBrush(Colors.LimeGreen);
                IndicatorLight2.Fill = new SolidColorBrush(Colors.LimeGreen);
            }

            UpdateHUD();

            if (playerHP <= 0)
            {
                StopPanicState();
                countdownTimer.Stop();
                CompositionTarget.Rendering -= PrecisionLoop;
                CompositionTarget.Rendering -= SteadyLoop;

                StopGameSounds();
                bgmPlayer.Stop();

                PlaySound(explodePlayer);

                await Task.Delay(1000);
                ChangeGameState(GameState.GameOver);

                await Task.Delay(2000);
                PlaySound(gameOverPlayer);
            }
        }

        private void TriggerDamageFlash()
        {
            DoubleAnimation flash = new DoubleAnimation(0.8, 0, TimeSpan.FromMilliseconds(300));
            DamageFlash.BeginAnimation(OpacityProperty, flash);
        }

        private void UpdateHUD()
        {
            txtHP.Text = playerHP.ToString();
            txtLevel.Text = currentLevel.ToString();
            txtTimer.Text = currentTimer.ToString("D2");
            txtScore.Text = playerScore.ToString();
            txtCurrency.Text = playerCurrency.ToString();

            if (currentState != GameState.GameOver && currentState != GameState.StartScreen)
            {
                UpdateShopButtons();

                if (playerHP > 0 && playerHP <= 30)
                {
                    if (!isPanicking)
                    {
                        isPanicking = true;
                        LowHPWarning.BeginAnimation(OpacityProperty, panicAnimation);
                    }
                }
                else
                {
                    StopPanicState();
                }
            }
            else
            {
                StopPanicState();
            }
        }

        private void StopPanicState()
        {
            if (isPanicking)
            {
                isPanicking = false;
                LowHPWarning.BeginAnimation(OpacityProperty, null);
                LowHPWarning.Opacity = 0;
            }
        }

        // ==========================================
        // BLACK MARKET SHOP LOGIC
        // ==========================================
        private void UpdateShopButtons()
        {
            int missingHP = 100 - playerHP;
            int fullCost = missingHP * 5;

            if (missingHP > 0)
            {
                btnHeal.Content = $"HEAL ({fullCost} C)";
                btnHeal.IsEnabled = (playerCurrency >= 5);
            }
            else
            {
                btnHeal.Content = "HP FULL";
                btnHeal.IsEnabled = false;
            }

            btnAddTimer.Content = "+1 SEC TO ALL (300 C)";
            btnAddTimer.IsEnabled = (playerCurrency >= 300);

            btnReveal.Content = "REVEAL WIRE (250 C)";
            btnReveal.IsEnabled = (playerCurrency >= 250);
        }

        private void btnHeal_Click(object sender, RoutedEventArgs e)
        {
            int missingHP = 100 - playerHP;

            int maxAffordableHeal = playerCurrency / 5;
            int actualHeal = Math.Min(missingHP, maxAffordableHeal);

            if (actualHeal > 0)
            {
                int finalCost = actualHeal * 5;
                playerCurrency -= finalCost;
                PlaySound(correctPlayer);
                ModifyHP(actualHeal);
            }
        }

        private void btnAddTimer_Click(object sender, RoutedEventArgs e)
        {
            if (playerCurrency >= 300)
            {
                playerCurrency -= 300;
                PlaySound(correctPlayer);
                baseWireTimer += 1;
                baseMinigameTimer += 1;
                currentTimer += 1;
                UpdateHUD();
            }
        }

        private void btnReveal_Click(object sender, RoutedEventArgs e)
        {
            if (playerCurrency >= 250)
            {
                playerCurrency -= 250;
                PlaySound(correctPlayer);
                UpdateHUD();

                btnReveal.IsEnabled = false;

                foreach (Button wire in WiresContainer.Children)
                {
                    if ((int)wire.Tag == 1)
                    {
                        wire.BorderBrush = new SolidColorBrush(Colors.Yellow);
                        wire.BorderThickness = new Thickness(4);
                        wire.Effect = new DropShadowEffect { Color = Colors.Yellow, BlurRadius = 15, ShadowDepth = 0 };
                    }
                }
            }
        }

        private void btnMainMenu_Click(object sender, RoutedEventArgs e)
        {
            gameOverPlayer.Stop();
            ChangeGameState(GameState.StartScreen);
        }

        private void btnStart_Click(object sender, RoutedEventArgs e)
        {
            StopGameSounds();
            explodePlayer.Stop();
            gameOverPlayer.Stop();

            PlaySound(bgmPlayer);

            playerHP = 100;
            currentLevel = 1;
            playerScore = 0;
            playerCurrency = 0;
            baseWireTimer = 15;
            baseMinigameTimer = 10;
            successfulDefuses = 0;
            totalDamageTaken = 0;
            totalDudsHit = 0;

            StopPanicState();

            IndicatorLight1.Fill = new SolidColorBrush(Color.FromRgb(68, 0, 0));
            IndicatorLight2.Fill = new SolidColorBrush(Color.FromRgb(68, 0, 0));

            ChangeGameState(GameState.WireSelection);
        }

        private void WinMinigame(int points)
        {
            countdownTimer.Stop();
            tickPlayer.Stop();
            PlaySound(correctPlayer);

            playerScore += points;
            successfulDefuses++;
            currentLevel++;

            playerCurrency += 50;
            if (currentLevel % 5 == 0) playerCurrency += 200;

            if (playerHP > 0) ChangeGameState(GameState.WireSelection);
        }

        private void LoseMinigame(int penaltyAmount = -15)
        {
            countdownTimer.Stop();
            tickPlayer.Stop();
            PlaySound(wrongPlayer);
            ModifyHP(penaltyAmount);

            if (playerHP > 0) ChangeGameState(GameState.WireSelection);
        }

        private void SetupWirePhase()
        {
            currentTimer = baseWireTimer;
            wireTries = 0;
            UpdateHUD();

            btnReveal.IsEnabled = (playerCurrency >= 250);

            wireCount = 4 + (currentLevel > 5 ? (currentLevel - 5) / 2 : 0);
            if (wireCount > 7) wireCount = 7;

            WiresContainer.Children.Clear();

            int safeWireIndex = rng.Next(wireCount);
            int dudWireIndex = rng.Next(wireCount);

            while (dudWireIndex == safeWireIndex) dudWireIndex = rng.Next(wireCount);

            for (int i = 0; i < wireCount; i++)
            {
                Button wire = new Button();
                wire.Style = (Style)FindResource("WireStyle");
                wire.Background = wireColors[rng.Next(wireColors.Length)];

                int wireType = 0;
                if (i == safeWireIndex) wireType = 1;
                else if (i == dudWireIndex) wireType = 2;

                wire.Tag = wireType;
                wire.IsEnabled = true;
                wire.Click += Wire_Click;
                WiresContainer.Children.Add(wire);
            }

            IndicatorLight1.Fill = new SolidColorBrush(Color.FromRgb(68, 0, 0));
            IndicatorLight2.Fill = new SolidColorBrush(Color.FromRgb(68, 0, 0));

            PlaySound(tickPlayer); // Resume ticking in Wire Phase
            countdownTimer.Start();
        }

        private void CountdownTimer_Tick(object sender, EventArgs e)
        {
            currentTimer--;
            UpdateHUD();

            if (currentTimer <= 0) LoseMinigame();
        }

        private void Wire_Click(object sender, RoutedEventArgs e)
        {
            Button clickedWire = sender as Button;
            int wireType = (int)clickedWire.Tag;

            wireTries++;

            if (wireType == 1) // 1 = SAFE WIRE
            {
                countdownTimer.Stop();
                tickPlayer.Stop(); // Ensure ticks stop immediately
                PlaySound(correctPlayer);

                int wireBonus = 50 - (wireTries * 10);
                if (wireBonus < 10) wireBonus = 10;
                playerCurrency += wireBonus;

                int gameChoice = rng.Next(5);
                switch (gameChoice)
                {
                    case 0: ChangeGameState(GameState.TimingPhase); break;
                    case 1: ChangeGameState(GameState.KeypadPhase); break;
                    case 2: ChangeGameState(GameState.TuningPhase); break;
                    case 3: ChangeGameState(GameState.ReroutingPhase); break;
                    case 4: ChangeGameState(GameState.SteadyHandPhase); break;
                }
            }
            else if (wireType == 2) // 2 = DUD WIRE
            {
                PlaySound(wrongPlayer);
                clickedWire.IsEnabled = false;
                totalDudsHit++;

                currentTimer -= 5;
                if (currentTimer <= 0) currentTimer = 1;
                UpdateHUD();
            }
            else // 0 = DEADLY WIRE 
            {
                PlaySound(wrongPlayer);
                ModifyHP(-20);
                clickedWire.IsEnabled = false;
            }
        }

        // ==========================================
        // MINI-GAME 1: PRECISION CUT
        // ==========================================
        private void SetupTimingPhase()
        {
            indicatorPos = 0;
            indicatorDirection = 1;
            indicatorSpeed = 2.0 + (currentLevel * 0.4);

            safeZoneWidth = 100 - (currentLevel * 3);
            if (safeZoneWidth < 20) safeZoneWidth = 20;

            safeZoneStart = rng.Next((int)(TimingCanvas.Width - safeZoneWidth));

            Canvas.SetLeft(SafeZoneRect, safeZoneStart);
            SafeZoneRect.Width = safeZoneWidth;

            currentTimer = baseMinigameTimer;
            UpdateHUD();
            countdownTimer.Start();
            CompositionTarget.Rendering += PrecisionLoop;
        }

        private void PrecisionLoop(object sender, EventArgs e)
        {
            indicatorPos += indicatorSpeed * indicatorDirection;

            if (indicatorPos >= TimingCanvas.Width - IndicatorRect.Width)
            {
                indicatorPos = TimingCanvas.Width - IndicatorRect.Width;
                indicatorDirection = -1;
            }
            else if (indicatorPos <= 0)
            {
                indicatorPos = 0;
                indicatorDirection = 1;
            }
            Canvas.SetLeft(IndicatorRect, indicatorPos);
        }

        private void btnCut_PreviewMouseDown(object sender, MouseButtonEventArgs e)
        {
            double indicatorCenter = indicatorPos + (IndicatorRect.Width / 2);
            double safeZoneEnd = safeZoneStart + safeZoneWidth;

            if (indicatorCenter >= safeZoneStart && indicatorCenter <= safeZoneEnd) WinMinigame(100);
            else LoseMinigame();
        }

        // ==========================================
        // MINI-GAME 2: KEYPAD OVERRIDE
        // ==========================================
        private async void SetupKeypadPhase()
        {
            txtKeypadTitle.Text = "MEMORIZE THE CODE!";
            txtKeypadTitle.Foreground = new SolidColorBrush(Colors.White);

            targetKeypadCode = $"{rng.Next(1, 10)}{rng.Next(1, 10)}{rng.Next(1, 10)}{rng.Next(1, 10)}";
            txtTargetCode.Text = targetKeypadCode;
            currentKeypadInput = "";
            KeypadGrid.IsEnabled = false;

            await Task.Delay(2000);
            if (currentState != GameState.KeypadPhase) return;

            txtKeypadTitle.Text = "ENTER THE CODE!";
            txtKeypadTitle.Foreground = new SolidColorBrush(Color.FromRgb(230, 57, 70));
            txtTargetCode.Text = "****";
            KeypadGrid.IsEnabled = true;

            currentTimer = baseMinigameTimer;
            UpdateHUD();
            countdownTimer.Start();
        }

        private void KeypadBtn_Click(object sender, RoutedEventArgs e)
        {
            Button btn = sender as Button;
            currentKeypadInput += btn.Content.ToString();
            txtTargetCode.Text = currentKeypadInput.PadRight(4, '*');

            if (currentKeypadInput.Length == 4)
            {
                if (currentKeypadInput == targetKeypadCode) WinMinigame(150);
                else LoseMinigame();
            }
        }

        // ==========================================
        // MINI-GAME 3: SIGNAL TUNING 
        // ==========================================
        private void SetupTuningPhase()
        {
            targetFreq = rng.Next(10, 99) + (rng.Next(0, 10) * 0.1);
            txtTargetFreq.Text = $"TARGET: {targetFreq:F1} MHz";

            FreqSlider.Value = 0;
            txtCurrentFreq.Text = "CURRENT: 0.0 MHz";

            currentTimer = baseMinigameTimer;
            UpdateHUD();
            countdownTimer.Start();
        }

        private void FreqSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (txtCurrentFreq != null) txtCurrentFreq.Text = $"CURRENT: {FreqSlider.Value:F1} MHz";
        }

        private void btnLockFreq_Click(object sender, RoutedEventArgs e)
        {
            double diff = Math.Abs(Math.Round(FreqSlider.Value, 1) - Math.Round(targetFreq, 1));

            if (diff == 0)
            {
                WinMinigame(100);
            }
            else
            {
                int dynamicPenalty = -15;

                if (diff <= 0.5) dynamicPenalty = -5;
                else if (diff <= 2.0) dynamicPenalty = -10;
                else if (diff <= 10.0) dynamicPenalty = -15;
                else dynamicPenalty = -25;

                LoseMinigame(dynamicPenalty);
            }
        }

        // ==========================================
        // MINI-GAME 4: POWER REROUTING
        // ==========================================
        private void SetupReroutingPhase()
        {
            reroutePairsFound = 0;
            firstRerouteBtn = null;
            RerouteGrid.Children.Clear();

            for (int i = rerouteColors.Length - 1; i > 0; i--)
            {
                int j = rng.Next(i + 1);
                var temp = rerouteColors[i];
                rerouteColors[i] = rerouteColors[j];
                rerouteColors[j] = temp;
            }

            for (int i = 0; i < 6; i++)
            {
                Button btn = new Button();
                btn.Style = (Style)FindResource("RerouteBtnStyle");
                btn.Background = rerouteColors[i];
                btn.Click += RerouteBtn_Click;
                RerouteGrid.Children.Add(btn);
            }

            currentTimer = baseMinigameTimer;
            UpdateHUD();
            countdownTimer.Start();
        }

        private void RerouteBtn_Click(object sender, RoutedEventArgs e)
        {
            Button clicked = sender as Button;

            if (firstRerouteBtn == null)
            {
                firstRerouteBtn = clicked;
                clicked.Opacity = 0.5;
            }
            else
            {
                if (clicked == firstRerouteBtn) return;

                Color color1 = ((SolidColorBrush)firstRerouteBtn.Background).Color;
                Color color2 = ((SolidColorBrush)clicked.Background).Color;

                if (color1 == color2)
                {
                    PlaySound(correctPlayer);
                    clicked.IsEnabled = false;
                    firstRerouteBtn.IsEnabled = false;
                    reroutePairsFound++;

                    if (reroutePairsFound >= 3) WinMinigame(150);
                }
                else
                {
                    PlaySound(wrongPlayer);
                    clicked.Opacity = 1.0;
                    firstRerouteBtn.Opacity = 1.0;
                }
                firstRerouteBtn = null;
            }
        }

        // ==========================================
        // MINI-GAME 5: STEADY HAND
        // ==========================================
        private void SetupSteadyHandPhase()
        {
            steadyFillWidth = 0;
            SteadyFill.Width = 0;
            isHoldingSteady = false;

            double maxLeft = SteadyCanvas.Width - SteadySafeZone.Width;
            Canvas.SetLeft(SteadySafeZone, rng.NextDouble() * maxLeft);

            currentTimer = baseMinigameTimer;
            UpdateHUD();
            countdownTimer.Start();

            CompositionTarget.Rendering += SteadyLoop;
        }

        private void btnSteady_MouseDown(object sender, MouseButtonEventArgs e)
        {
            isHoldingSteady = true;
        }

        private void btnSteady_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!isHoldingSteady) return;

            isHoldingSteady = false;
            CompositionTarget.Rendering -= SteadyLoop;

            double fillEdge = steadyFillWidth;
            double safeLeft = Canvas.GetLeft(SteadySafeZone);
            double safeRight = safeLeft + SteadySafeZone.Width;

            if (fillEdge >= safeLeft && fillEdge <= safeRight) WinMinigame(150);
            else LoseMinigame();
        }

        private void SteadyLoop(object sender, EventArgs e)
        {
            if (isHoldingSteady)
            {
                steadyFillWidth += 4.0 + (currentLevel * 0.5);
                if (steadyFillWidth > SteadyCanvas.Width) steadyFillWidth = SteadyCanvas.Width;
                SteadyFill.Width = steadyFillWidth;
            }
        }

        // ==========================================
        // VIDEO LOOPING
        // ==========================================
        private void SillyBackgroundVideo_MediaEnded(object sender, RoutedEventArgs e)
        {
            SillyBackgroundVideo.Position = TimeSpan.Zero;
            SillyBackgroundVideo.Play();
        }

        private void FrierenVideo_MediaEnded(object sender, RoutedEventArgs e)
        {
            FrierenVideo.Position = TimeSpan.Zero;
            FrierenVideo.Play();
        }
    }
}