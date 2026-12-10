using Fantasy.Shared.Resources;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.Localization;

namespace Fantasy.Frontend.Shared;

public partial class InputImage
{
    private string? imageBase64;
    private string? fileName;

    [Inject] private IStringLocalizer<Literals> Localizer { get; set; } = null!;

    [Parameter] public string? Label { get; set; }
    [Parameter] public string? ImageURL { get; set; }
    [Parameter] public EventCallback<string> ImageSelected { get; set; }

    protected override void OnParametersSet()
    {
        base.OnParametersSet();
        if (string.IsNullOrWhiteSpace(Label))
        {
            Label = Localizer["Image"];
        }
    }

    private async Task OnChange(InputFileChangeEventArgs e)
    {
        var file = e.File;
        if (file != null)
        {
            fileName = file.Name;

            // Las fotos del teléfono pesan varios MB: se reducen antes de subirlas.
            var resized = await file.RequestImageFileAsync(file.ContentType, 800, 800);
            using var stream = new MemoryStream();
            await resized.OpenReadStream(maxAllowedSize: 5 * 1024 * 1024).CopyToAsync(stream);
            imageBase64 = Convert.ToBase64String(stream.ToArray());
            ImageURL = null;
            await ImageSelected.InvokeAsync(imageBase64);
            StateHasChanged();
        }
    }
}