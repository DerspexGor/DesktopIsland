using DesktopIsland.Extensions;
using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Windows.Input;

namespace DesktopIsland.Services;

public sealed partial class TrayIconService : IDisposable
{
    // Без явной ширины меню в SecondWindow при первом открытии может измериться слишком узким
    private const double MenuItemMinWidth = 130;

    private readonly TaskbarIcon _taskbarIcon;
    private readonly MenuFlyoutItem _dockVisibilityItem;

    public TrayIconService()
    {
        _dockVisibilityItem = new MenuFlyoutItem
        {
            MinWidth = MenuItemMinWidth,
            Command = new RelayCommand(
                () => App.Instance.WindowManager.ToggleDock()
            )
        };

        _taskbarIcon = new TaskbarIcon
        {
            Visibility = Visibility.Visible,
            ContextMenuMode = ContextMenuMode.SecondWindow,
            ToolTipText = "DesktopIsland",
            Icon = new System.Drawing.Icon(Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico")),
            ContextFlyout = CreateContextMenu(),
            MenuActivation = PopupActivationMode.LeftOrRightClick
        };

        App.Instance.WindowManager.ManualHiddenChanged += UpdateDockMenuItem;

        UpdateDockMenuItem();

        _taskbarIcon.ForceCreate();
    }

    private MenuFlyout CreateContextMenu()
    {
        return new MenuFlyout
        {
            AreOpenCloseAnimationsEnabled = false,
            Items =
            {
                _dockVisibilityItem,

                new MenuFlyoutItem
                {
                    Text = "Settings",
                    MinWidth = MenuItemMinWidth,
                    Icon = new FontIcon { Glyph = Glyphs.Settings },
                    Command = new RelayCommand(
                        () => App.Instance.WindowManager.ShowSettings()
                    )
                },

                new MenuFlyoutSeparator(),

                new MenuFlyoutItem
                {
                    Text = "Exit",
                    MinWidth = MenuItemMinWidth,
                    Icon = new FontIcon { Glyph = Glyphs.Exit },
                    Command = new RelayCommand(
                        () => App.Instance.Shutdown()
                    )
                }
            }
        };
    }

    private void UpdateDockMenuItem()
    {
        bool hidden = App.Instance.WindowManager.IsManuallyHidden;

        _dockVisibilityItem.Text = hidden ? "Show Dock" : "Hide Dock";
        _dockVisibilityItem.Icon = new FontIcon { Glyph = hidden ? Glyphs.Show : Glyphs.Hide };
    }

    public void Dispose()
    {
        App.Instance.WindowManager.ManualHiddenChanged -= UpdateDockMenuItem;
        _taskbarIcon.Dispose();
    }

    private sealed partial class RelayCommand(Action execute) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => execute();
    }
}
