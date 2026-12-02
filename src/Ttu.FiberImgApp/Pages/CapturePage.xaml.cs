using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Ttu.FiberImgApp.ViewModels;

namespace Ttu.FiberImgApp.Pages;

public sealed partial class CapturePage : Page
{
    public CaptureViewModel ViewModel { get; }

    public CapturePage()
    {
        ViewModel = App.Services.GetRequiredService<CaptureViewModel>();
        InitializeComponent();
        Loaded += OnLoaded;
        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(CaptureViewModel.IsReviewVisible))
            {
                ReviewPanel.Visibility = ViewModel.IsReviewVisible ? Visibility.Visible : Visibility.Collapsed;
            }

            if (e.PropertyName is nameof(CaptureViewModel.ShowPlaceholderOverlay))
            {
                PlaceholderOverlay.Visibility = ViewModel.ShowPlaceholderOverlay
                    ? Visibility.Visible
                    : Visibility.Collapsed;
            }
        };
        ReviewPanel.Visibility = Visibility.Collapsed;
        PlaceholderOverlay.Visibility = Visibility.Visible;
        ViewModel.ConfirmReplaceUnsavedAsync = ConfirmReplaceUnsavedAsync;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.RefreshStatus();
        PlaceholderOverlay.Visibility = ViewModel.ShowPlaceholderOverlay
            ? Visibility.Visible
            : Visibility.Collapsed;
        await ViewModel.AutoConnectOnceAsync();
        await ViewModel.LoadPreviewCommand.ExecuteAsync(null);
    }

    private async void SaveSessionButton_Click(object sender, RoutedEventArgs e) => await ShowSaveDialogAsync();

    /// <summary>Shows the Save session dialog. Returns true when the session was saved.</summary>
    private async Task<bool> ShowSaveDialogAsync()
    {
        var defaultName = ViewModel.BuildDefaultSessionName();
        var nameBox = new TextBox { Header = "Session folder name", Text = ViewModel.SuggestFolderName() };
        var imageBox = new TextBox
        {
            Header = "Image name",
            Text = ViewModel.SuggestImageName(),
            PlaceholderText = "Leave blank to use the folder name",
        };
        var example = new TextBlock { Opacity = 0.75, TextWrapping = TextWrapping.WrapWholeWords };

        void UpdateExample()
        {
            var name = string.IsNullOrWhiteSpace(imageBox.Text) ? nameBox.Text.Trim() : imageBox.Text.Trim();
            if (name.Length == 0)
                name = defaultName;
            var count = ViewModel.KeptImageCount;
            example.Text = count switch
            {
                <= 0 => $"Images are saved as {name}_1, {name}_2, …",
                1 => $"The image is saved as {name}_1.",
                2 => $"Images are saved as {name}_1 and {name}_2.",
                _ => $"{count} images are saved as {name}_1, {name}_2, … {name}_{count}.",
            };
        }

        nameBox.TextChanged += (_, _) => UpdateExample();
        imageBox.TextChanged += (_, _) => UpdateExample();
        UpdateExample();

        var panel = new StackPanel { Spacing = 12, MinWidth = 380 };
        panel.Children.Add(nameBox);
        panel.Children.Add(imageBox);
        panel.Children.Add(example);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Save session",
            PrimaryButtonText = "Save",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
            Content = panel,
        };
        dialog.Opened += (_, _) => nameBox.SelectAll();

        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary)
            return false;

        return await ViewModel.SaveSessionWithNameAsync(nameBox.Text, imageBox.Text);
    }

    /// <summary>Before a new run replaces unsaved images: save them first, discard them, or keep them and cancel.</summary>
    private async Task<bool> ConfirmReplaceUnsavedAsync(int imageCount)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = "Save the last sample first?",
            Content = new TextBlock
            {
                Text = $"The {imageCount} image{(imageCount == 1 ? string.Empty : "s")} from the last run have not been saved. " +
                       "Starting a new run will replace them.",
                TextWrapping = TextWrapping.WrapWholeWords,
            },
            PrimaryButtonText = "Save first",
            SecondaryButtonText = "Discard and start",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Primary,
        };

        switch (await dialog.ShowAsync())
        {
            case ContentDialogResult.Primary:
                return await ShowSaveDialogAsync();
            case ContentDialogResult.Secondary:
                ViewModel.DiscardSession();
                return true;
            default:
                return false;
        }
    }

    private async void DiscardSessionButton_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel.HasUnsavedImages)
        {
            var count = ViewModel.KeptImageCount;
            var dialog = new ContentDialog
            {
                XamlRoot = XamlRoot,
                Title = "Discard these images?",
                Content = new TextBlock
                {
                    Text = $"The {count} unsaved image{(count == 1 ? string.Empty : "s")} will be deleted. This cannot be undone.",
                    TextWrapping = TextWrapping.WrapWholeWords,
                },
                PrimaryButtonText = "Discard",
                CloseButtonText = "Keep them",
                DefaultButton = ContentDialogButton.Close,
            };
            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
                return;
        }

        ViewModel.DiscardSession();
    }

    private void DeleteImage_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ReviewImageItem item })
        {
            ViewModel.DeleteReviewImageCommand.Execute(item);
        }
    }

    private void Preview_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        ViewModel.OpenLiveFullscreenCommand.Execute(null);
    }

    private void ReviewItem_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ReviewImageItem item })
        {
            ViewModel.OpenReviewFullscreenCommand.Execute(item);
        }
    }
}