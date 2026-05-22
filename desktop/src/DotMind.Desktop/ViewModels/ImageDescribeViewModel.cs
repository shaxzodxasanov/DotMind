// Picks an image, sends it to /api/image/describe, and shows the AI description.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;
using Microsoft.Win32;

namespace DotMind.Desktop.ViewModels;

public sealed partial class ImageDescribeViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly SpeechService _speech;

    [ObservableProperty] private string? imagePath;
    [ObservableProperty] private bool isLoading;
    [ObservableProperty] private string status = "Pick an image to describe.";
    [ObservableProperty] private ImageDescriptionResponse? description;

    public ImageDescribeViewModel(DotMindApiClient api, SpeechService speech)
    {
        _api = api;
        _speech = speech;
    }

    [RelayCommand]
    private void PickImage()
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Images (*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp)|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.webp",
        };
        if (dlg.ShowDialog() == true) ImagePath = dlg.FileName;
    }

    [RelayCommand]
    public async Task DescribeAsync()
    {
        if (string.IsNullOrWhiteSpace(ImagePath)) return;
        IsLoading = true;
        Status = "Describing…";
        try
        {
            Description = await _api.DescribeImageAsync(ImagePath);
            Status = Description is null
                ? "No description returned."
                : "Done.";
        }
        catch (Exception ex) { Status = ex.Message; }
        finally { IsLoading = false; }
    }

    [RelayCommand]
    private void SpeakDescription()
    {
        if (Description is null) return;
        _speech.Speak(Description.LongDescription);
    }
}
