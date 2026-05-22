// Handles file selection / drag-drop and POSTing to /api/documents.
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DotMind.Core;
using DotMind.Desktop.Services;
using Microsoft.Win32;

namespace DotMind.Desktop.ViewModels;

public sealed partial class UploadViewModel : ObservableObject
{
    private readonly DotMindApiClient _api;
    private readonly AppStateService _state;

    [ObservableProperty] private string? selectedPath;
    [ObservableProperty] private bool isUploading;
    [ObservableProperty] private string statusText = "Ready. Drag a PDF or image into the drop zone, or pick a file.";
    [ObservableProperty] private DocumentUploadResponse? lastUploaded;

    public UploadViewModel(DotMindApiClient api, AppStateService state)
    {
        _api = api;
        _state = state;
    }

    [RelayCommand]
    private void PickFile()
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose a document to translate",
            Filter = "Documents (*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp;*.txt)|" +
                     "*.pdf;*.png;*.jpg;*.jpeg;*.tif;*.tiff;*.bmp;*.txt|All files (*.*)|*.*",
        };
        if (dlg.ShowDialog() == true) SelectedPath = dlg.FileName;
    }

    [RelayCommand]
    public async Task UploadAsync()
    {
        if (string.IsNullOrWhiteSpace(SelectedPath)) return;
        IsUploading = true;
        StatusText = $"Uploading {System.IO.Path.GetFileName(SelectedPath)}…";
        try
        {
            var resp = await _api.UploadDocumentAsync(SelectedPath);
            LastUploaded = resp;
            if (resp is null)
            {
                StatusText = "Upload failed — backend did not return a document id.";
                return;
            }
            StatusText = $"Uploaded · id {resp.Id}";
            // Make this the active document for downstream views.
            _state.ActiveDocument = new DocumentRead(
                resp.Id, resp.Filename, resp.MimeType, resp.SizeBytes, null, null,
                DateTime.UtcNow);
        }
        catch (Exception ex)
        {
            StatusText = $"Upload failed: {ex.Message}";
        }
        finally { IsUploading = false; }
    }

    public async Task HandleDroppedFileAsync(string path)
    {
        SelectedPath = path;
        await UploadAsync();
    }
}
