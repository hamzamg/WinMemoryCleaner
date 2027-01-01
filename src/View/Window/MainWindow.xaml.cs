// Copyright (c) Igor Mundstein.
// SPDX-License-Identifier: GPL-3.0-only
// Source: https://github.com/IgorMundstein/WinMemoryCleaner

using Microsoft.Win32;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace WinMemoryCleaner
{
    public partial class MainWindow : View
    {
        private const double MinimumVisiblePixels = 64;

        private bool _isPositionInitialized;
        private readonly MainViewModel _viewModel;

        public MainWindow()
        {
            // Check if application is shutting down
            if (Application.Current != null && Application.Current.Dispatcher != null && Application.Current.Dispatcher.HasShutdownStarted)
            {
                return;
            }

            InitializeComponent();

            IsVisibleChanged += OnWindowVisibleChanged;
            Loaded += OnLoaded;
            LocationChanged += OnWindowLocationChanged;

            _viewModel = DataContext as MainViewModel;

            if (_viewModel != null)
            {
                _viewModel.OnAddProcessToExclusionListCommandCompleted += OnAddProcessToExclusionListCommandCompleted;
                _viewModel.OnLanguageChangeCompleted += Refresh;
                _viewModel.OnNavigateUriCommandCompleted += OnNavigateUriCommandCompleted;
                _viewModel.OnOptimizeCommandCompleted += OnOptimizeCommandCompleted;
                _viewModel.OnRemoveProcessFromExclusionListCommandCompleted += () => SetFocusTo(ProcessExclusionList);
                _viewModel.OnResetSettingsCompleted += OnResetSettingsCompleted;
            }

            // Slider
            var sliderPreviewMouseLeftButtonDownEvent = new MouseButtonEventHandler((sender, e) =>
                {
                    var slider = (Slider)sender;
                    var track = slider.Template.FindName("PART_Track", slider) as Track;

                    if (!slider.IsMoveToPointEnabled || track == null || track.Thumb == null || track.Thumb.IsMouseOver)
                    {
                        return;
                    }

                    track.Thumb.UpdateLayout();
                    track.Thumb.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left)
                    {
                        RoutedEvent = MouseLeftButtonDownEvent,
                        Source = track.Thumb
                    });
                });

            AutoOptimizationIntervalSlider.AddHandler(PreviewMouseLeftButtonDownEvent, sliderPreviewMouseLeftButtonDownEvent, true);
            AutoOptimizationMemoryUsageSlider.AddHandler(PreviewMouseLeftButtonDownEvent, sliderPreviewMouseLeftButtonDownEvent, true);
            FontSizeSlider.AddHandler(PreviewMouseLeftButtonDownEvent, sliderPreviewMouseLeftButtonDownEvent, true);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);

            DragMove();
        }

        private void CenterWindowOnScreen()
        {
            var workArea = SystemParameters.WorkArea;
            Left = workArea.Left + (workArea.Width - ActualWidth) / 2;
            Top = workArea.Top + (workArea.Height - ActualHeight) / 2;
        }

        private void CloseToTheNotificationArea()
        {
            if (Visibility == Visibility.Visible)
            {
                // Close any open modal dialogs first to prevent blocking
                CloseOwnedDialogs();

                // Save position before hiding
                SaveWindowPosition();

                Hide();
                ShowInTaskbar = false;
            }
        }

        private void CloseOwnedDialogs()
        {
            foreach (var window in OwnedWindows.Cast<View>().ToArray())
            {
                if (window != null && window.IsDialog && window.IsLoaded && window.Visibility == Visibility.Visible)
                {
                    window.Close();
                }
            }
        }

        internal static Point ClampWindowPosition(double left, double top, double width, double height, Rect virtualScreen, Rect primaryWorkArea)
        {
            if (double.IsNaN(left) || double.IsInfinity(left) ||
                double.IsNaN(top) || double.IsInfinity(top) ||
                double.IsNaN(width) || double.IsInfinity(width) ||
                double.IsNaN(height) || double.IsInfinity(height) ||
                width <= 0 || height <= 0 ||
                virtualScreen.IsEmpty || primaryWorkArea.IsEmpty)
            {
                return CenterWindowOnPrimaryWorkArea(width, height, primaryWorkArea);
            }

            var visibleWidth = Math.Min(left + width, virtualScreen.Right) - Math.Max(left, virtualScreen.Left);
            var visibleHeight = Math.Min(top + height, virtualScreen.Bottom) - Math.Max(top, virtualScreen.Top);

            if (visibleWidth < Math.Min(width, MinimumVisiblePixels) || visibleHeight < Math.Min(height, MinimumVisiblePixels))
            {
                return CenterWindowOnPrimaryWorkArea(width, height, primaryWorkArea);
            }

            left = ClampAxis(left, width, virtualScreen.Left, virtualScreen.Right);
            top = ClampAxis(top, height, virtualScreen.Top, virtualScreen.Bottom);

            if (left < primaryWorkArea.Right && left + width > primaryWorkArea.Left &&
                top < primaryWorkArea.Bottom && top + height > primaryWorkArea.Top)
            {
                left = ClampAxis(left, width, primaryWorkArea.Left, primaryWorkArea.Right);
                top = ClampAxis(top, height, primaryWorkArea.Top, primaryWorkArea.Bottom);
            }

            return new Point(left, top);
        }

        private static double ClampAxis(double value, double size, double min, double max)
        {
            if (size >= max - min)
            {
                return min;
            }

            if (value < min)
            {
                return min;
            }

            return value + size > max ? max - size : value;
        }

        private static Point CenterWindowOnPrimaryWorkArea(double width, double height, Rect workArea)
        {
            if (workArea.IsEmpty || double.IsNaN(width) || double.IsInfinity(width) || double.IsNaN(height) || double.IsInfinity(height))
            {
                return new Point(0, 0);
            }

            return new Point(workArea.Left + Math.Max(0, workArea.Width - width) / 2, workArea.Top + Math.Max(0, workArea.Height - height) / 2);
        }

        private void EnsureWindowIsVisible()
        {
            var virtualScreen = new Rect(SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight);
            var position = ClampWindowPosition(Left, Top, ActualWidth, ActualHeight, virtualScreen, SystemParameters.WorkArea);

            Left = position.X;
            Top = position.Y;
        }

        /// <summary>Saves the current window position to settings.</summary>
        private void SaveWindowPosition()
        {
            if (WindowState != WindowState.Normal)
            {
                return;
            }

            // Round to prevent fractional pixel drift
            Settings.PositionLeft = Math.Round(Left);
            Settings.PositionTop = Math.Round(Top);
            Settings.Save();
        }

        private void SetFocusTo(object element, bool force = false)
        {
            var uiElement = element as UIElement;
            var inputElement = element as IInputElement;

            if (uiElement == null || inputElement == null)
            {
                return;
            }

            if (!uiElement.IsEnabled || !uiElement.IsVisible || !uiElement.Focusable)
            {
                return;
            }

            if (!force && uiElement.IsFocused)
            {
                return;
            }

            if (force && uiElement.IsFocused)
            {
                // Move focus to the window itself to ensure button loses focus
                Focus();

                // Then re-focus the element after a brief delay to allow animation state to reset
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    Keyboard.Focus(uiElement);
                    FocusManager.SetFocusedElement(this, inputElement);
                }), System.Windows.Threading.DispatcherPriority.Input);
            }
            else
            {
                // Normal focus - immediate
                Keyboard.ClearFocus();
                Keyboard.Focus(uiElement);
                FocusManager.SetFocusedElement(this, inputElement);
            }
        }

        /// <summary>Updates the visibility of non-dialog owned windows.</summary>
        private void UpdateOwnedWindowsVisibility(bool isVisible)
        {
            var visibility = isVisible ? Visibility.Visible : Visibility.Hidden;

            foreach (var window in OwnedWindows.Cast<View>())
            {
                if (window != null && !window.IsDialog && window.IsLoaded)
                {
                    window.Visibility = visibility;
                }
            }
        }

        /// <summary>Called when the add process to exclusion list command is completed.</summary>
        private void OnAddProcessToExclusionListCommandCompleted()
        {
            ProcessExclusionScrollViewer.ScrollToEnd();
        }

        private void OnBrowseProcessExecutableClick(object sender, RoutedEventArgs e)
        {
            if (_viewModel == null)
            {
                return;
            }

            var dialog = new OpenFileDialog
            {
                CheckFileExists = true,
                CheckPathExists = true,
                Filter = "Executable files (*.exe)|*.exe",
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Multiselect = false,
                Title = Localizer.String.ProcessExclusionList
            };

            if (dialog.ShowDialog(this) == true && _viewModel.AddProcessFromExecutablePath(dialog.FileName))
            {
                SetFocusTo(Optimize);
            }
        }

        private void OnCloseButtonClick(object sender, RoutedEventArgs e)
        {
            if (Settings.CloseToTheNotificationArea)
            {
                SetFocusTo(Optimize);

                CloseToTheNotificationArea();

                App.ReleaseMemory();
            }
            else
            {
                App.Shutdown();
            }
        }

        private void OnComboBoxMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            SetFocusTo(Optimize);
        }

        /// <summary>Called when the compact mode button is clicked.</summary>
        private void OnCompactModeButtonClick(object sender, RoutedEventArgs e)
        {
            SetFocusTo(Optimize);
        }

        private void OnSupportMenuItemClick(object sender, RoutedEventArgs e)
        {
            var window = new SupportWindow(this);

            window.ShowDialog();

            SetFocusTo(Optimize);
        }

        private void OnHelpButtonClick(object sender, RoutedEventArgs e)
        {
            var button = (Button)sender;
            var contextMenu = button.Resources["HelpContextMenu"] as ContextMenu;

            if (contextMenu != null)
            {
                contextMenu.IsOpen = true;
                contextMenu.Placement = PlacementMode.Bottom;
                contextMenu.PlacementTarget = button;
            }
        }

        /// <summary>Called when the help button receives a right mouse button down event.</summary>
        private void OnHelpButtonPreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
        {
            SetFocusTo(Optimize);
            e.Handled = true;
        }

        private void OnMinimizeButtonClick(object sender, RoutedEventArgs e)
        {
            SetFocusTo(Optimize);

            WindowState = WindowState.Minimized;
        }

        /// <summary>Called when the navigate URI command is completed.</summary>
        private void OnNavigateUriCommandCompleted()
        {
            SetFocusTo(Optimize);
        }

        /// <summary>Called when the optimize command is completed.</summary>
        private void OnOptimizeCommandCompleted()
        {
            if (Settings.CloseAfterOptimization)
            {
                if (Settings.CloseToTheNotificationArea)
                {
                    SetFocusTo(Optimize, force: true);
                    CloseToTheNotificationArea();
                }
                else
                {
                    var shutdownTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    shutdownTimer.Tick += (sender, args) =>
                    {
                        shutdownTimer.Stop();
                        App.Shutdown();
                    };
                    shutdownTimer.Start();
                }
            }
            else
            {
                _viewModel.IsBusy = false;

                // Wait for the button to be enabled before trying to refocus it
                // The button is disabled while IsOptimizationRunning = true
                Dispatcher.BeginInvoke(new Action(() => SetFocusTo(Optimize, force: true)), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        private void OnProcessesDropDownOpened(object sender, EventArgs e)
        {
            _viewModel.RaisePropertyChanged(() => _viewModel.Processes);
        }

        /// <summary>Called when the reset settings to default configuration menu item is clicked.</summary>
        private void OnResetSettingsToDefaultConfigurationClick(object sender, RoutedEventArgs e)
        {
            var window = new MessageDialog(this, Localizer.String.ResetConfirmation, Enums.Dialog.Button.No, Enums.Dialog.Button.Yes);

            var result = window.ShowDialog();

            if (result == true && _viewModel.ResetSettingsToDefaultConfigurationCommand.CanExecute(null))
            {
                _viewModel.ResetSettingsToDefaultConfigurationCommand.Execute(null);
            }

            SetFocusTo(Optimize);
        }

        private void OnResetSettingsCompleted()
        {
            CenterWindowOnScreen();
        }

        /// <summary>Called when a tray icon checkbox is checked or unchecked.</summary>
        private void OnTrayIconItemCheckBoxChecked(object sender, RoutedEventArgs e)
        {
            var checkBox = sender as CheckBox;
            if (checkBox != null)
            {
                SetFocusTo(checkBox);
            }
        }

        /// <summary>Called when a tray icon checkbox is unchecked.</summary>
        private void OnTrayIconItemCheckBoxUnchecked(object sender, RoutedEventArgs e)
        {
            var checkBox = sender as CheckBox;
            if (checkBox != null)
            {
                SetFocusTo(checkBox);
            }
        }

        private void OnWindowMouseDown(object sender, MouseButtonEventArgs e)
        {
            SetFocusTo(Optimize);
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            SetFocusTo(Optimize);

            // Restore window position from settings or center if not set
            if (!double.IsNaN(Settings.PositionLeft) && !double.IsNaN(Settings.PositionTop))
            {
                Left = Settings.PositionLeft;
                Top = Settings.PositionTop;

                // Ensure window is visible on screen
                EnsureWindowIsVisible();
            }
            else
            {
                // First run - center the window
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            // Mark position as initialized to prevent saving during window setup
            _isPositionInitialized = true;
        }

        private void OnWindowLocationChanged(object sender, EventArgs e)
        {
            if (_isPositionInitialized && WindowState == WindowState.Normal && IsLoaded)
            {
                SaveWindowPosition();
            }
        }

        private void OnWindowVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (IsVisible)
            {
                // Ensure main window is visible on screen
                if (IsLoaded && WindowState == WindowState.Normal)
                {
                    EnsureWindowIsVisible();
                }

                // Restore visibility of non-dialog owned windows
                UpdateOwnedWindowsVisibility(true);
            }
            else
            {
                // Hide non-dialog owned windows
                UpdateOwnedWindowsVisibility(false);
            }
        }
    }
}
