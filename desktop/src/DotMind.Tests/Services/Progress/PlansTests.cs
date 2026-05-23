// Tests that the Plans factory picks the right step labels and baseline
// weights based on the input MIME-type. The Package flow's behavior is
// especially important because DOCX inputs skip the (slow) Claude vision
// call and we want the UI to reflect that with a different first-step
// label and a smaller baseline weight.

using DotMind.Desktop.Services.Progress;
using Xunit;

namespace DotMind.Tests.Services.Progress;

public sealed class PlansTests
{
    private const string DocxMime =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    private const string PdfMime = "application/pdf";

    [Fact]
    public void Upload_Has_One_Step()
    {
        var plan = Plans.For(ProgressAction.Upload);
        Assert.Single(plan.Steps);
        Assert.Equal("progress.title.upload", plan.TitleKey);
    }

    [Fact]
    public void Extract_For_Pdf_Has_Two_Steps()
    {
        var plan = Plans.For(ProgressAction.Extract, PdfMime);
        Assert.Equal(2, plan.Steps.Count);
        Assert.Equal("progress.step.extract.1.pdf", plan.Steps[0].LabelKey);
    }

    [Fact]
    public void Extract_For_Docx_Has_One_Step()
    {
        var plan = Plans.For(ProgressAction.Extract, DocxMime);
        Assert.Single(plan.Steps);
        Assert.Equal("progress.step.extract.1.docx", plan.Steps[0].LabelKey);
    }

    [Fact]
    public void Convert_For_Pdf_Uses_Vision_Step()
    {
        var plan = Plans.For(ProgressAction.Convert, PdfMime);
        Assert.Equal("progress.step.convert.1.pdf", plan.Steps[0].LabelKey);
        Assert.True(plan.Steps[0].WeightSeconds >= 10,
            "PDF layout extraction should carry a meaningful baseline weight");
    }

    [Fact]
    public void Convert_For_Docx_Skips_Vision_Step()
    {
        var plan = Plans.For(ProgressAction.Convert, DocxMime);
        Assert.Equal("progress.step.convert.1.docx", plan.Steps[0].LabelKey);
        Assert.True(plan.Steps[0].WeightSeconds < 10,
            "DOCX layout read is local, should have a tiny baseline weight");
    }

    [Fact]
    public void Package_For_Pdf_Has_Six_Steps_Starting_With_Vision()
    {
        var plan = Plans.For(ProgressAction.Package, PdfMime, imageCount: 0);
        Assert.Equal(6, plan.Steps.Count);
        Assert.Equal("progress.step.package.1.pdf", plan.Steps[0].LabelKey);
        Assert.Equal("progress.step.package.5", plan.Steps[4].LabelKey);
    }

    [Fact]
    public void Package_For_Docx_Replaces_Only_The_First_Step_Label()
    {
        var plan = Plans.For(ProgressAction.Package, DocxMime, imageCount: 0);
        Assert.Equal(6, plan.Steps.Count);
        Assert.Equal("progress.step.package.1.docx", plan.Steps[0].LabelKey);
        // The other steps are shared.
        Assert.Equal("progress.step.package.2", plan.Steps[1].LabelKey);
        Assert.Equal("progress.step.package.6", plan.Steps[5].LabelKey);
    }

    [Fact]
    public void Package_Image_Step_Weight_Scales_With_Image_Count()
    {
        var noImages = Plans.For(ProgressAction.Package, PdfMime, imageCount: 0);
        var manyImages = Plans.For(ProgressAction.Package, PdfMime, imageCount: 20);
        Assert.True(manyImages.Steps[5].WeightSeconds > noImages.Steps[5].WeightSeconds,
            "More images should push more weight into the assets step");
    }
}
