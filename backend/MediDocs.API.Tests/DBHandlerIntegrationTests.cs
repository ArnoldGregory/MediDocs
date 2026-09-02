using System.Data;
using MediDocs.API.Models;

namespace MediDocs.API.Tests;

// Integration tests that exercise DBHandler (and therefore the stored
// procedures / schema.sql) against a fresh scratch database per run.
//
// NOTE: DBHandler's RunSproc swallows exceptions and returns an empty table on
// failure, so these tests assert on the happy path only — which is exactly what
// we want to lock down: SP names, parameter binding and seed data.
public sealed class DBHandlerIntegrationTests : IClassFixture<TestDbFixture>
{
    private readonly DBHandler _db;
    private readonly string _testConnString;

    public DBHandlerIntegrationTests(TestDbFixture fixture)
    {
        _db = fixture.Db;
        _testConnString = fixture.TestConnString;
    }

    private static string Str(DataRow row, string col) =>
        Convert.ToString(row[col]) ?? "";

    private static long Long(DataRow row, string col) =>
        Convert.ToInt64(row[col]);

    // ── Tenancy / seed data ──────────────────────────────────────────────────
    [Fact]
    public void GetFacilities_Returns_Seeded_Facilities()
    {
        var dt = _db.GetFacilities();
        Assert.True(dt.Rows.Count >= 2, "expected at least the 2 seeded facilities");
        var names = dt.Rows.Cast<DataRow>().Select(r => Str(r, "name")).ToList();
        Assert.Contains("Kenyatta National Hospital", names);
    }

    [Fact]
    public void GetDashboardStats_Returns_Single_Row_With_Counts()
    {
        var dt = _db.GetDashboardStats(1);
        Assert.Equal(1, dt.Rows.Count);
        Assert.True(Long(dt.Rows[0], "total_patients") >= 2, "seeded patients for facility 1");
        Assert.True(Long(dt.Rows[0], "total_documents") >= 0);
    }

    [Fact]
    public void GetDocumentsForStatusCounts_Groups_By_Status()
    {
        var dt = _db.GetDocumentsForStatusCounts(1);
        foreach (DataRow row in dt.Rows)
            Assert.Matches("^(Pending|Processing|Completed|Failed)$", Str(row, "status"));
    }

    // ── Auth data (validate_login / menu) ───────────────────────────────────
    [Fact]
    public void ValidateLogin_Finds_Admin_By_Email()
    {
        var dt = _db.ValidateUserLogin("admin@medidocs.local");
        Assert.Single(dt.Rows);
        Assert.Equal("ADMIN", Str(dt.Rows[0], "role_type"));
    }

    [Fact]
    public void Menu_Includes_Dashboard_For_Admin()
    {
        // get_menu 'main' mode returns the top-level menus for profile (role) 1.
        var dt = _db.GetMenuData(1, "main", "");
        var names = dt.Rows.Cast<DataRow>().Select(r => Str(r, "main_menu_name")).ToList();
        Assert.Contains("Dashboard", names);
        Assert.Contains("Ingestion", names);
    }

    // ── Document lifecycle (add → status → retry → delete) ──────────────────
    [Fact]
    public void Document_Lifecycle_Roundtrips()
    {
        long docId = _db.AddDocument(1, "test.pdf", "uploads/documents/1/test.pdf", "pdf", 1234, "IntegrationTest");
        Assert.True(docId > 0, "add_document should return a positive id");

        var byId = _db.GetDocument(1, docId);
        Assert.Single(byId.Rows);
        Assert.Equal("Pending", Str(byId.Rows[0], "status"));

        Assert.True(_db.RetryDocument(1, docId));
        Assert.True(_db.UpdateDocumentStatus(docId, "Completed", ocrText: "lorem ipsum"));

        Assert.True(_db.DeleteDocument(1, docId));
        Assert.Empty(_db.GetDocument(1, docId).Rows);
    }

    [Fact]
    public void ClaimPendingDocuments_Only_Claims_Pending()
    {
        long a = _db.AddDocument(1, "a.pdf", "uploads/documents/1/a.pdf", "pdf", 1, "T");
        long b = _db.AddDocument(1, "b.pdf", "uploads/documents/1/b.pdf", "pdf", 1, "T");

        var claimed = _db.ClaimPendingDocuments(100);
        Assert.Contains(a, claimed);
        Assert.Contains(b, claimed);

        // A second claim after they became Processing must be empty.
        Assert.Empty(_db.ClaimPendingDocuments(100));
    }

    // ── Patients / encounters ────────────────────────────────────────────────
    [Fact]
    public void FindOrCreatePatient_Deduplicates_By_National_Id()
    {
        long first = _db.FindOrCreatePatient(1, "Test", "Bot", "1990-01-01", "M", "0700000000", "NID-12345");
        long second = _db.FindOrCreatePatient(1, "Other", "Name", "1999-12-31", "F", "0700111111", "NID-12345");
        Assert.Equal(first, second);
    }

    [Fact]
    public void GetPatients_Searches_By_Term()
    {
        var dt = _db.GetPatients(1, "Wanjiku");
        Assert.True(dt.Rows.Count >= 1, "seeded Jane Wanjiku should match");
        Assert.Contains("Wanjiku", Str(dt.Rows[0], "last_name"));
    }

    [Fact]
    public void SearchEncounters_Finds_Malaria_Records()
    {
        var dt = _db.SearchEncounters(1, "malaria");
        Assert.True(dt.Rows.Count >= 1, "seeded malaria encounters should match");
        Assert.Equal("Malaria (Plasmodium falciparum); Dehydration", Str(dt.Rows[0], "diagnoses"));
    }

    // ── Review workflow (low-confidence → PendingReview → approve) ──────────
    [Fact]
    public void ReviewQueue_Is_Empty_After_Fresh_Seed()
    {
        Assert.Empty(_db.GetDocumentsPendingReview(1).Rows);
    }

    [Fact]
    public void LowConfidence_Then_Approve_Commits_Patient_And_Encounter()
    {
        const string extracted = "{" +
            "\"patient\":{\"first_name\":\"Riziki\",\"last_name\":\"Njeri\",\"dob\":\"1993-04-10\",\"gender\":\"F\",\"national_id\":\"REV-0099\"}," +
            "\"encounter\":{\"symptoms\":\"fever\",\"diagnoses\":\"Malaria\",\"prescriptions\":\"ACT daily\"}}";

        long docId = _db.AddDocument(1, "review.pdf", "uploads/documents/1/review.pdf", "pdf", 1, "IntegrationTest");
        Assert.True(_db.UpdateDocumentStatus(docId, "PendingReview", ocrText: "fever", extractedJson: extracted, confidence: 0.4));

        var queue = _db.GetDocumentsPendingReview(1);
        Assert.Contains(queue.Rows.Cast<DataRow>(), r => Long(r, "id") == docId);
        Assert.Equal((decimal)0.4, (decimal)queue.Rows.Cast<DataRow>().First(r => Long(r, "id") == docId)["confidence"]);

        _db.ReviewDocument(1, docId, "APPROVE", "Dr. Reviewer");

        var done = _db.GetDocument(1, docId);
        var row = done.Rows[0];
        Assert.Equal("Completed", Str(row, "status"));
        Assert.Equal("Dr. Reviewer", Str(row, "reviewed_by"));
        Assert.True(Long(row, "patient_id") > 0, "approve should commit a patient");
        Assert.True(Long(row, "encounter_id") > 0, "approve should commit an encounter");
        Assert.Equal((decimal)0.4, (decimal)row["confidence"]);
    }

    [Fact]
    public void Reject_Marks_Document_Failed()
    {
        long docId = _db.AddDocument(1, "reject.pdf", "uploads/documents/1/reject.pdf", "pdf", 1, "IntegrationTest");
        Assert.True(_db.UpdateDocumentStatus(docId, "PendingReview", confidence: 0.2));

        _db.ReviewDocument(1, docId, "REJECT", "Dr. Reviewer");

        var row = _db.GetDocument(1, docId).Rows[0];
        Assert.Equal("Failed", Str(row, "status"));
    }

    [Fact]
    public void Reprocess_Requeues_Document_To_Pending()
    {
        long docId = _db.AddDocument(1, "reprocess.pdf", "uploads/documents/1/reprocess.pdf", "pdf", 1, "IntegrationTest");
        Assert.True(_db.UpdateDocumentStatus(docId, "PendingReview", confidence: 0.5));

        _db.ReviewDocument(1, docId, "REPROCESS", "Dr. Reviewer");

        var row = _db.GetDocument(1, docId).Rows[0];
        Assert.Equal("Pending", Str(row, "status"));
    }

    // ── Audit trail ──────────────────────────────────────────────────────────
    [Fact]
    public void AuditTrail_Records_And_Reads_Back()
    {
        Assert.True(_db.AddAuditTrail("IntegrationTest", "TEST", "audit roundtrip", "/test", "127.0.0.1", 1));
        var dt = _db.GetAuditTrail(null, null, 1);
        Assert.True(dt.Rows.Count >= 1);
        Assert.Contains(dt.Rows.Cast<DataRow>(), r => Str(r, "action_description") == "audit roundtrip");
    }

    // ── Admin user directory (get_users / approve_user) ──────────────────────
    [Fact]
    public void GetUsers_Lists_Seeded_Accounts_With_Scoping()
    {
        var all = _db.GetUsers(0, "");
        Assert.True(all.Rows.Count >= 3, "expected the 3 seeded users");
        Assert.Contains(all.Rows.Cast<DataRow>(), r => Str(r, "username") == "admin");
        Assert.Contains(all.Rows.Cast<DataRow>(), r => Str(r, "username") == "clerk");

        // Facility-scoped: facility 1 holds admin + doctor (not the clerk of facility 2).
        var f1 = _db.GetUsers(1, "");
        var names = f1.Rows.Cast<DataRow>().Select(r => Str(r, "username")).ToList();
        Assert.DoesNotContain("clerk", names);
    }

    [Fact]
    public void GetUsers_Filters_By_Search_Term()
    {
        var dt = _db.GetUsers(0, "Wanjiku");
        // No seeded user matches "Wanjiku" in name/email/username.
        Assert.Empty(dt.Rows);
    }

    [Fact]
    public void ApproveUser_Toggles_Approval_Flag()
    {
        long id = _db.AddUser(1, "aprv_test", "aprv@medidocs.local",
            BCrypt.Net.BCrypt.HashPassword("x"), "A", "B", "CLERK");

        Assert.True(_db.ApproveUser(id, false));
        var row = _db.ValidateUserLoginById(id).Rows[0];
        Assert.Equal(0, Convert.ToInt32(row["approved"]));

        Assert.True(_db.ApproveUser(id, true));
        row = _db.ValidateUserLoginById(id).Rows[0];
        Assert.Equal(1, Convert.ToInt32(row["approved"]));

        // Isolate the scratch DB: soft-delete the probe user.
        using (var conn = new MySqlConnector.MySqlConnection(_testConnString))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE users SET is_deleted = 1 WHERE id = @id";
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }
    }
}