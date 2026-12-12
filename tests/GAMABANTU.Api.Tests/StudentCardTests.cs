using GAMABANTU.Shared;

namespace GAMABANTU.Api.Tests;

public sealed class StudentCardTests
{
    private static readonly DateTime Now = new(2026, 12, 12);
    private const string Nim = "23/512345/TK/56789";

    private static CardForm Form(string name = "Dimas Pratama", string nim = Nim, string? read = Nim, CardKind kind = CardKind.Student, bool agreed = true, string? photo = "photo") =>
        new(kind, name, nim, photo, read, agreed);

    [Theory]
    [InlineData("23/512345/TK/56789", Nim)]
    [InlineData(" 23 / 512345 / tk / 56789 ", Nim)]
    [InlineData("23/51234/TK/56789", null)]
    [InlineData("5264 2212 3456 7890", null)]
    [InlineData("23/512345/TK/567890", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Nim_must_have_the_right_shape(string? typed, string? expected) => Assert.Equal(expected, StudentCards.CleanNim(typed));

    [Fact]
    public void Nim_gives_faculty_and_year()
    {
        Assert.Equal("Teknik", StudentCards.Faculty(Nim));
        Assert.Equal(2023, StudentCards.Year(Nim));
        Assert.Null(StudentCards.Faculty("23/512345/ZZ/56789"));
    }

    [Theory]
    [InlineData("DIMAS PRATAMA", "Dimas Pratama", true)]
    [InlineData("M. Rizky", "Muhammad Rizky Pratama", true)]
    [InlineData("Dimas", "Dimas Pratama", true)]
    [InlineData("Budi Santoso", "Dimas Pratama", false)]
    [InlineData("Dimas Santoso", "Dimas Pratama", false)]
    [InlineData("D. P.", "Dimas Pratama", false)]
    [InlineData("", "Dimas Pratama", false)]
    public void Names_match_when_the_shorter_one_fits(string a, string b, bool same) => Assert.Equal(same, StudentCards.SameName(a, b));

    [Fact]
    public void Reads_name_and_nim_from_the_card_text()
    {
        var read = StudentCards.Read("UNIVERSITAS GADJAH MADA\nKARTU TANDA MAHASISWA\nNama : DIMAS PRATAMA\nNIM 23/512345|TK/56789\n", "Dimas Pratama");
        Assert.Equal(new CardText("Dimas Pratama", Nim), read);
    }

    [Fact]
    public void Reads_another_name_so_support_can_compare_it() =>
        Assert.Equal("Budi Santoso", StudentCards.Read("UNIVERSITAS GADJAH MADA\nBUDI SANTOSO\n", "Dimas Pratama").Name);

    [Fact]
    public void Unreadable_text_gives_nothing() => Assert.Equal(new CardText(null, null), StudentCards.Read("~~ 1 ..", "Dimas Pratama"));

    [Fact]
    public void Form_says_what_is_missing()
    {
        Assert.Null(StudentCards.Problem(Form(), Now));
        Assert.NotNull(StudentCards.Problem(Form(photo: null), Now));
        Assert.NotNull(StudentCards.Problem(Form(name: " "), Now));
        Assert.NotNull(StudentCards.Problem(Form(nim: "123"), Now));
        Assert.NotNull(StudentCards.Problem(Form(nim: "31/512345/TK/56789"), Now));
        Assert.NotNull(StudentCards.Problem(Form(agreed: false), Now));
        Assert.Null(StudentCards.Problem(Form(nim: "", kind: CardKind.Staff), Now));
    }

    [Fact]
    public void The_app_says_yes_only_when_everything_matches()
    {
        Assert.Null(StudentCards.NeedsSupport(Form(), "Dimas Pratama", nimTaken: false));
        Assert.NotNull(StudentCards.NeedsSupport(Form(), "Dimas Pratama", nimTaken: true));
        Assert.NotNull(StudentCards.NeedsSupport(Form(), "Budi Santoso", nimTaken: false));
        Assert.NotNull(StudentCards.NeedsSupport(Form(read: null), "Dimas Pratama", nimTaken: false));
        Assert.NotNull(StudentCards.NeedsSupport(Form(read: "23/512346/TK/56789"), "Dimas Pratama", nimTaken: false));
        Assert.NotNull(StudentCards.NeedsSupport(Form(nim: "23/512345/ZZ/56789", read: "23/512345/ZZ/56789"), "Dimas Pratama", nimTaken: false));
        Assert.NotNull(StudentCards.NeedsSupport(Form(kind: CardKind.Registration), "Dimas Pratama", nimTaken: false));
    }

    [Theory]
    [InlineData(CardState.None, false)]
    [InlineData(CardState.Waiting, false)]
    [InlineData(CardState.Refused, false)]
    [InlineData(CardState.Checked, true)]
    public void Only_a_checked_account_can_post_and_claim(CardState state, bool allowed) =>
        Assert.Equal(allowed, StudentCards.CanUse(new UserAccount { Card = new() { State = state } }));

    [Fact]
    public void Trust_line_never_promises_a_check_that_was_not_done()
    {
        Assert.Equal("UGM card not checked yet · New here", new Person { Faculty = "Teknik" }.TrustLine);
        Assert.Equal("UGM card checked · Teknik 2023 · 12 tasks done", new Person { Faculty = "Teknik", Year = 2023, CardChecked = true, TasksDone = 12 }.TrustLine);
    }

    [Fact]
    public void Jobs_for_you_follow_the_chosen_kinds_and_areas()
    {
        var t = new TaskItem { Category = Category.Cleaning, Location = "Sendowo" };
        Assert.True(PlaceRules.ForYou(t, null, [], []));
        Assert.True(PlaceRules.ForYou(t, null, [Category.Cleaning], ["Sendowo"]));
        Assert.False(PlaceRules.ForYou(t, null, [Category.Pets], []));
        Assert.False(PlaceRules.ForYou(t, null, [], ["Sekip"]));
        t.Location = "Jalan Teknika Selatan";
        Assert.True(PlaceRules.ForYou(t, new(-7.7725, 110.3704), [], ["Sendowo"]));
    }
}
