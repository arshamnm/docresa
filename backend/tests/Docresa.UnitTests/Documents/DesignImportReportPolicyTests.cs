using Docresa.Infrastructure.Documents;
using Xunit;

namespace Docresa.UnitTests.Documents;

public sealed class DesignImportReportPolicyTests
{
    [Fact]
    public void Requires_each_warning_id_and_rejects_unrelated_acknowledgements()
    {
        const string report = "{\"entries\":[{\"id\":\"warn-a\",\"code\":\"loss_a\",\"severity\":\"warning\",\"sourcePath\":null,\"affectedElementIds\":[],\"result\":\"rasterized\",\"message\":\"A was rasterized.\"},{\"id\":\"warn-b\",\"code\":\"loss_b\",\"severity\":\"warning\",\"sourcePath\":null,\"affectedElementIds\":[],\"result\":\"skipped\",\"message\":\"B was skipped.\"}]}";

        Assert.Equal("import_acknowledgement_required", DesignImportReportPolicy.Assess(report, ["warn-a"], false).BlockingCode);
        Assert.Equal("invalid_warning_acknowledgement", DesignImportReportPolicy.Assess(report, ["other"], false).BlockingCode);
        Assert.True(DesignImportReportPolicy.Assess(report, ["warn-a", "warn-b"], false).CanCommit);
    }

    [Fact]
    public void Separates_flattened_import_confirmation_from_warning_acknowledgement()
    {
        const string report = "{\"entries\":[{\"id\":\"flattened\",\"code\":\"flattened_import\",\"severity\":\"warning\",\"sourcePath\":null,\"affectedElementIds\":[],\"result\":\"flattened\",\"message\":\"The import is one flattened image.\"}]}";

        Assert.Equal("flattened_acknowledgement_required", DesignImportReportPolicy.Assess(report, ["flattened"], false).BlockingCode);
        Assert.True(DesignImportReportPolicy.Assess(report, ["flattened"], true).CanCommit);
    }

    [Fact]
    public void Blocks_reports_with_unsupported_content_and_fails_closed_on_malformed_reports()
    {
        const string blocking = "{\"entries\":[{\"id\":\"unsupported\",\"code\":\"no_fallback\",\"severity\":\"blocking\",\"sourcePath\":null,\"affectedElementIds\":[],\"result\":\"blocked\",\"message\":\"No faithful fallback is available.\"}]}";
        Assert.Equal("import_blocked", DesignImportReportPolicy.Assess(blocking, ["unsupported"], true).BlockingCode);
        Assert.Equal("invalid_import_report", DesignImportReportPolicy.Assess("{\"requiresAcknowledgement\":true}", [], false).BlockingCode);
    }
}
