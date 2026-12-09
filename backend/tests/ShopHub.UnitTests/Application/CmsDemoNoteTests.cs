using FluentAssertions;
using ShopHub.Application.Features.Admin;

namespace ShopHub.UnitTests.Application;

// Phase 15 A2: the "sample content" note of the seeded policy pages disappears on a live site, the rest of the page stays
public class CmsDemoNoteTests
{
    [Fact]
    public void Strip_removes_only_the_note_paragraph()
    {
        var html = "<h2>1. Phạm vi</h2><p>Nội dung chính.</p>\n" + CmsDemoNote.Html;
        CmsDemoNote.Strip(html).Should().Be("<h2>1. Phạm vi</h2><p>Nội dung chính.</p>");
    }

    [Fact]
    public void Strip_also_finds_the_note_after_an_admin_edit_reformatted_it()
    {
        // The admin editor's sanitiser keeps plain tags: the note may come back without <em> or with other text around it
        var html = $"<p>Đoạn đầu.</p><p>Ghi chú: {CmsDemoNote.Text}.</p><p>Đoạn cuối.</p>";
        CmsDemoNote.Strip(html).Should().Be("<p>Đoạn đầu.</p><p>Đoạn cuối.</p>");
        CmsDemoNote.Strip("<p>Không có ghi chú.</p>").Should().Be("<p>Không có ghi chú.</p>");
    }
}
