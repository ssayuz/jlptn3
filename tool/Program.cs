// N3 모의고사 빌더: sets/NN.json → NN/문제지 PDF, 청해 MP3, 해답 PDF
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using QuestPDF.Elements;

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.EnableDetailedLayoutErrors = Environment.GetEnvironmentVariable("JLPT_DEBUG") != null;
foreach (var font in new[] { "yumin.ttf", "yumindb.ttf", "msgothic.ttc", "malgun.ttf", "malgunbd.ttf" })
    QuestPDF.Drawing.FontManager.RegisterFontFromStream(File.OpenRead(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), font)));
// 책용 글꼴: 한국어 본문 Noto Serif KR, 표지 Gmarket Sans (없으면 건너뜀)
foreach (var fp in new[]
{
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ssayuz-factory", "fonts", "NotoSerifKR-Regular.ttf"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads", "ssayuz-factory", "fonts", "NotoSerifKR-Bold.ttf"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts", "GmarketSansTTFLight.ttf"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts", "GmarketSansTTFMedium.ttf"),
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "Windows", "Fonts", "GmarketSansTTFBold.ttf"),
})
    if (File.Exists(fp)) QuestPDF.Drawing.FontManager.RegisterFontFromStream(File.OpenRead(fp));
var root = Environment.GetEnvironmentVariable("JLPT_ROOT") ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
var outRoot = Environment.GetEnvironmentVariable("JLPT_OUT") ?? root;
var only = args.Where(a => !a.StartsWith("-")).ToHashSet();
bool noAudio = args.Contains("--no-audio");
var loaded = new List<(string no, JsonNode set)>();
foreach (var f in Directory.GetFiles(Path.Combine(root, "sets"), "*.json").OrderBy(x => x))
{
    var no = Path.GetFileNameWithoutExtension(f);
    if (only.Count > 0 && !only.Contains(no)) continue;
    var set = JsonNode.Parse(File.ReadAllText(f))!;
    Check.Run(set, no);
    if (int.Parse(no) >= 9) Balance.Run(set, no);
    loaded.Add((no, set));
}
if (args.Contains("--book"))
{
    // 15회 전체를 한 권으로: book/ 에 내지·표지 PDF
    Book.Build(loaded, Directory.CreateDirectory(Path.Combine(outRoot, "book")).FullName);
    return;
}
foreach (var (no, set) in loaded)
{
    Console.WriteLine($"[{no}] 정답 분포 " + string.Join(" ", Check.AllChoice(set).GroupBy(q => q["a"].I()).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
    var dir = Directory.CreateDirectory(Path.Combine(outRoot, no)).FullName;
    Paper.Build(set, no, dir);
    Paper.BuildSheet(set, no, Path.Combine(dir, $"N3模試_第{no}回_解答用紙.pdf"));
    Paper.BuildAnswers(set, no, Path.Combine(dir, $"N3模試_第{no}回_解答・スクリプト・単語.pdf"));
    if (!noAudio) Audio.Build(set, no, Path.Combine(dir, $"N3模試_第{no}回_聴解.mp3"), Path.Combine(root, ".cache"));
    Console.WriteLine($"[{no}] done");
}

static class J
{
    public static string S(this JsonNode? n) => n?.GetValue<string>() ?? "";
    public static int I(this JsonNode? n) => n?.GetValue<int>() ?? 0;
    public static IEnumerable<JsonNode> A(this JsonNode? n) => n?.AsArray().Select(x => x!) ?? [];
    public static string[] Strs(this JsonNode? n) => n.A().Select(x => x.S()).ToArray();
}

static class Check
{
    static readonly (string path, int count)[] Counts =
    [
        ("moji.p1", 8), ("moji.p2", 6), ("moji.p3", 11), ("moji.p4", 5), ("moji.p5", 5),
        ("bunpo.p1", 13), ("bunpo.p2", 5), ("dokkai.p4", 4), ("dokkai.p5", 2),
        ("chokai.p1", 6), ("chokai.p2", 6), ("chokai.p3", 3), ("chokai.p4", 4), ("chokai.p5", 9),
    ];
    public static void Run(JsonNode s, string no)
    {
        var errs = new List<string>();
        foreach (var (p, c) in Counts)
        {
            var parts = p.Split('.');
            int n = s[parts[0]]?[parts[1]]?.AsArray().Count ?? 0;
            if (n != c) errs.Add($"{p}: {n}개 (필요 {c})");
        }
        foreach (var q in AllChoice(s))
        {
            var o = q["o"].A().Count();
            var a = q["a"].I();
            if (a < 1 || a > o) errs.Add($"정답 범위 오류: {q.ToJsonString()[..Math.Min(80, q.ToJsonString().Length)]}");
        }
        foreach (var q in s["bunpo"]!["p2"].A())
        {
            var ord = q["order"].A().Select(x => x.I()).OrderBy(x => x);
            if (!ord.SequenceEqual([1, 2, 3, 4])) errs.Add("★ 순서 오류: " + q["pre"].S());
        }
        if (errs.Count > 0) throw new Exception($"[{no}] 데이터 오류\n" + string.Join("\n", errs));
    }
    public static IEnumerable<JsonNode> AllChoice(JsonNode s)
    {
        foreach (var p in new[] { "p1", "p2", "p3", "p4", "p5" }) foreach (var q in s["moji"]![p].A()) yield return q;
        foreach (var q in s["bunpo"]!["p1"].A()) yield return q;
        foreach (var q in s["bunpo"]!["p3"]!["items"].A()) yield return q;
        foreach (var q in s["dokkai"]!["p4"].A()) yield return q;
        foreach (var t in s["dokkai"]!["p5"].A()) foreach (var q in t["qs"].A()) yield return q;
        foreach (var q in s["dokkai"]!["p6"]!["qs"].A()) yield return q;
        foreach (var q in s["dokkai"]!["p7"]!["qs"].A()) yield return q;
        foreach (var p in new[] { "p1", "p2", "p3", "p4", "p5" }) foreach (var q in s["chokai"]![p].A()) yield return q;
    }
}

// 정답 번호가 한쪽으로 몰리지 않도록, 문제군마다 정답 위치를 고르게 재배치한다(정답 보기와 목표 위치 보기를 맞바꿈).
static class Balance
{
    public static void Run(JsonNode s, string no)
    {
        IEnumerable<JsonNode> M(string p) => s["moji"]![p].A();
        IEnumerable<JsonNode> C(string p) => s["chokai"]![p].A();
        var dok = s["dokkai"]!["p4"].A()
            .Concat(s["dokkai"]!["p5"].A().SelectMany(t => t["qs"].A()))
            .Concat(s["dokkai"]!["p6"]!["qs"].A())
            .Concat(s["dokkai"]!["p7"]!["qs"].A().Where(q => !Lettered(q)));
        var groups = new (string, IEnumerable<JsonNode>)[]
        {
            ("m1", M("p1")), ("m2", M("p2")), ("m3", M("p3")), ("m4", M("p4")), ("m5", M("p5")),
            ("b1", s["bunpo"]!["p1"].A()), ("b3", s["bunpo"]!["p3"]!["items"].A()), ("d", dok),
            ("c1", C("p1")), ("c2", C("p2")), ("c3", C("p3")), ("c45", C("p4").Concat(C("p5"))),
        };
        foreach (var (name, items) in groups)
        {
            var list = items.ToList();
            int seed = (no + name).Aggregate(17, (h, ch) => h * 31 + ch);
            var rnd = new Random(seed);
            var targets = list.Select((q, i) => i % q["o"]!.AsArray().Count + 1).OrderBy(_ => rnd.Next()).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var q = list[i]; var o = q["o"]!.AsArray();
                int a = q["a"].I(), t = Math.Min(targets[i], o.Count);
                if (a == t) continue;
                string va = o[a - 1].S(), vt = o[t - 1].S();
                o[a - 1] = vt; o[t - 1] = va; q["a"] = t;
            }
        }
    }
    // 보기가 Ａ/Ｂ처럼 순서가 의미 있는 경우는 건드리지 않는다.
    static bool Lettered(JsonNode q) => q["o"].Strs().All(x => x.Length <= 4 && x.All(c => "ＡＢＣＤとと、".Contains(c)));
}

static class Paper
{
    const string Min = "Yu Mincho", Goth = "MS Gothic", Ko = "Malgun Gothic";
    static readonly string[] Circ = ["", "１", "２", "３", "４"];
    static readonly string[] Circ2 = ["", "①", "②", "③", "④"];

    // [ ]로 감싼 부분에 밑줄
    static void Rich(TextDescriptor t, string s)
    {
        var parts = System.Text.RegularExpressions.Regex.Split(s, @"(\[[^\]]*\])");
        foreach (var p in parts)
        {
            if (p.Length == 0) continue;
            if (p.StartsWith("[")) t.Span(p[1..^1]).Underline();
            else t.Span(p);
        }
    }

    // ── 레이아웃: JLPT 공식 문제집 느낌(A4, 바깥쪽 회색 영역 탭, 머리글/쪽번호, 넉넉한 여백) ──
    static readonly PageSize PaperSize = PageSizes.A4;
    const string TabGray = "#8A8A8A";
    static readonly string[] TabOrder = ["文字語彙", "文法", "読解", "聴解"];

    // 책 쪽 장식: 바깥쪽 회색 탭(도련까지), 머리글, 쪽번호. 홀수 쪽=오른쪽 면.
    public sealed class Chrome(string head, string? tab, bool folio) : IDynamicComponent
    {
        public DynamicComponentComposeResult Compose(DynamicContext ctx)
        {
            bool recto = ctx.PageNumber % 2 == 1;
            var size = ctx.AvailableSize;
            IContainer Out(IContainer x) => recto ? x.AlignRight() : x.AlignLeft();
            var el = ctx.CreateElement(c => c.Width(size.Width).Height(size.Height).Layers(l =>
            {
                l.PrimaryLayer();
                if (head.Length > 0)
                    Out(l.Layer().PaddingTop(15, Unit.Millimetre).PaddingHorizontal(28, Unit.Millimetre))
                        .Text(head).FontFamily(Goth, Ko).FontSize(8.5f).FontColor(Colors.Grey.Darken2);
                if (folio)
                    Out(l.Layer().PaddingBottom(15, Unit.Millimetre).PaddingHorizontal(23, Unit.Millimetre).AlignBottom())
                        .Text(ctx.PageNumber.ToString()).FontFamily(Goth).FontSize(10);
                if (tab != null)
                {
                    int idx = Math.Max(0, Array.IndexOf(TabOrder, tab));
                    // 탭 20mm(도련 3 + 보이는 부분 17). 글자는 재단선에서 12mm 이상 안쪽.
                    var box = Out(l.Layer().PaddingTop(45 + idx * 50, Unit.Millimetre))
                        .Width(20, Unit.Millimetre).Height(40, Unit.Millimetre).Background(TabGray);
                    (recto ? box.PaddingLeft(0.8f, Unit.Millimetre).AlignLeft() : box.PaddingRight(0.8f, Unit.Millimetre).AlignRight())
                        .AlignMiddle().Text(string.Join("\n", tab.ToCharArray()))
                        .FontFamily(Goth).FontSize(11).FontColor(Colors.White).LineHeight(1.2f);
                }
            }));
            return new DynamicComponentComposeResult { Content = el, HasMoreContent = false };
        }
    }

    static void Num(IContainer c, string n) =>
        c.Width(9, Unit.Millimetre).Height(6, Unit.Millimetre).Border(0.8f).AlignCenter().AlignMiddle()
         .Text(n).FontFamily(Goth).FontSize(10).Bold();

    static void Options(ColumnDescriptor col, string[] o)
    {
        int max = o.Max(x => x.Length);
        int cols = max <= 6 ? 4 : max <= 15 ? 2 : 1;
        col.Item().PaddingLeft(13, Unit.Millimetre).PaddingTop(3).PaddingBottom(BookMode ? 4 : 12).Table(tb =>
        {
            tb.ColumnsDefinition(cd => { for (int i = 0; i < cols; i++) cd.RelativeColumn(); });
            for (int i = 0; i < o.Length; i++)
            {
                var opt = o[i];
                tb.Cell().PaddingBottom(4).PaddingRight(6).Text(t => { t.Span($"{i + 1}　").FontFamily(Goth); Rich(t, opt); });
            }
        });
    }

    static void Question(ColumnDescriptor col, string n, string q, string[] o)
    {
        col.Item().ShowEntire().Column(c =>
        {
            c.Item().Row(r =>
            {
                r.ConstantItem(13, Unit.Millimetre).Element(x => Num(x, n));
                r.RelativeItem().PaddingTop(1).Text(t => Rich(t, q));
            });
            Options(c, o);
        });
    }

    // 問題 머리 줄: 굵은 고딕 "問題１" + 지시문
    static void Instr(ColumnDescriptor col, string label, string text) =>
        col.Item().PaddingTop(4).PaddingBottom(BookMode ? 7 : 14).Text(t =>
        {
            t.DefaultTextStyle(x => x.FontFamily(Goth).FontSize(11.5f).LineHeight(1.55f));
            t.Span(label + "　").Bold().FontSize(13);
            t.Span(text);
        });

    // 청해용 큰 머리글
    static void BigHead(ColumnDescriptor col, string label, string text)
    {
        col.Item().Text(label).FontFamily(Goth).FontSize(24).Bold();
        col.Item().PaddingTop(4).PaddingBottom(16).Text(text).FontFamily(Goth).FontSize(11.5f).LineHeight(1.6f);
    }

    static void Boxed(ColumnDescriptor col, string text) =>
        col.Item().PaddingVertical(6).Border(0.8f).PaddingVertical(10).PaddingHorizontal(12)
           .Text(t => { t.DefaultTextStyle(x => x.LineHeight(BookMode ? 1.55f : 1.75f)); Rich(t, text); });

    static void Passage(ColumnDescriptor col, string text) =>
        col.Item().PaddingTop(4).PaddingBottom(10).PaddingHorizontal(4)
           .Text(t => { t.DefaultTextStyle(x => x.LineHeight(BookMode ? 1.65f : 1.9f)); Rich(t, text); });

    // 책 모드: 재단 A4(210×297) + 사방 도련 3mm = 216×303. 탭은 바깥쪽 가장자리까지(도련), 글자는 재단선에서 10mm 이상 안쪽.
    public static bool BookMode;
    public static string BookNo = "";
    public static readonly PageSize A4Bleed = new(216, 303, Unit.Millimetre);

    public static void BookPage(IDocumentContainer d, string head, string? tab, bool folio, Action<ColumnDescriptor> body,
                                string font = Min, float size = 10.5f)
    {
        d.Page(p =>
        {
            p.Size(A4Bleed);
            p.MarginHorizontal(23, Unit.Millimetre);   // 재단선에서 20mm
            p.MarginTop(22, Unit.Millimetre);
            p.MarginBottom(22, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(font, Min, Ko).FontSize(size).LineHeight(1.45f));
            p.Foreground().Dynamic(new Chrome(head, tab, folio));
            p.Content().Column(body);
        });
    }

    static void Section(IDocumentContainer d, string head, string tab, Action<ColumnDescriptor> body)
    {
        if (BookMode) { BookPage(d, $"第{int.Parse(BookNo)}回　{head}", tab, true, body); return; }
        d.Page(p =>
        {
            p.Size(PaperSize);
            p.MarginLeft(20, Unit.Millimetre);
            p.MarginRight(24, Unit.Millimetre);
            p.MarginTop(14, Unit.Millimetre);
            p.MarginBottom(13, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(Min, Ko).FontSize(12).LineHeight(1.6f));
            // 오른쪽 가장자리 회색 탭(세로 글씨)
            p.Foreground().AlignRight().AlignMiddle().Width(10, Unit.Millimetre).Height(36, Unit.Millimetre)
             .Background(TabGray).AlignCenter().AlignMiddle()
             .Text(string.Join("\n", tab.ToCharArray())).FontFamily(Goth).FontSize(11.5f).FontColor(Colors.White).LineHeight(1.25f);
            p.Header().PaddingBottom(10).AlignRight().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontFamily(Goth).FontSize(8.5f).FontColor(Colors.Grey.Darken2));
                t.Span(head + " − ");
                t.CurrentPageNumber();
            });
            p.Content().Column(body);
            p.Footer().AlignRight().Width(24, Unit.Millimetre).BorderTop(0.6f).PaddingTop(2).AlignRight()
             .Text(t => { t.DefaultTextStyle(x => x.FontFamily(Goth).FontSize(10).Italic()); t.CurrentPageNumber(); });
        });
    }

    // 영역 첫머리 제목(단독 PDF에서도 어느 회차·영역인지 보이도록)
    static void Title(ColumnDescriptor col, string no, string name, string time)
    {
        col.Item().PaddingBottom(14).BorderBottom(1.2f).PaddingBottom(4).Row(r =>
        {
            r.RelativeItem().Text(t =>
            {
                t.DefaultTextStyle(x => x.FontFamily(Goth));
                t.Span($"N3 模擬試験 第{int.Parse(no)}回　").FontSize(10);
                t.Span(name).FontSize(15).Bold();
            });
            r.AutoItem().AlignBottom().Text(time).FontFamily(Goth).FontSize(10);
        });
    }

    public static void Cover(IDocumentContainer d, string no)
    {
        if (BookMode)
        {
            // 책: 회차 표지(오른쪽 면) + 청해 음성 QR
            BookPage(d, "", null, false, c =>
            {
                c.Item().Section($"set{no}").Text($"日本語能力試験 模擬試験　第{int.Parse(no)}回").FontFamily(Goth).FontSize(19).Bold().AlignCenter();
                c.Item().PaddingTop(18).AlignCenter().Text("N3").FontFamily(Goth).FontSize(84).Bold();
                c.Item().PaddingTop(8).AlignCenter().Text("言語知識（文字・語彙・文法）・読解・聴解").FontFamily(Goth).FontSize(13).Bold();
                c.Item().PaddingTop(4).AlignCenter().Text("（140分）").FontFamily(Goth).FontSize(13);
                c.Item().PaddingTop(16).Border(1).Padding(10).Column(n =>
                {
                    n.Item().AlignCenter().PaddingBottom(4).Text("注　意").FontFamily(Goth).FontSize(13);
                    foreach (var line in new[]
                    {
                        "1. 時間：文字・語彙 30分／文法・読解 70分／聴解 40分",
                        "2. 解答は、この回のあとにある解答用紙にマークしてください。",
                        "3. この模擬試験は学習用に新しく作成したもので、実際の試験問題ではありません。",
                    }) n.Item().PaddingBottom(3).Text(line).FontSize(10);
                });
                c.Item().PaddingTop(16).AlignCenter().Row(r =>
                {
                    r.ConstantItem(26, Unit.Millimetre).Height(26, Unit.Millimetre).Svg(Qr.Svg(Qr.AudioUrl(no)));
                    r.ConstantItem(5, Unit.Millimetre);
                    r.AutoItem().AlignMiddle().Column(q =>
                    {
                        q.Item().Text("聴解音声  청해 음성").FontFamily(Goth).FontSize(11).Bold();
                        q.Item().Text("QR을 찍으면 이 회의 MP3가 바로 재생됩니다.").FontFamily("Noto Serif KR").FontSize(9);
                        q.Item().Text("github.com/ssayuz/jlptn3").FontFamily(Goth).FontSize(9);
                    });
                });
            });
            return;
        }
        d.Page(p =>
        {
            p.Size(PaperSize);
            p.Margin(16, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(Goth, Ko));
            p.Content().Column(c =>
            {
                c.Item().PaddingTop(16).AlignCenter().Text($"日本語能力試験 模擬試験　第{int.Parse(no)}回").FontSize(21).Bold();
                c.Item().PaddingTop(26).AlignCenter().Text("N3").FontSize(92).Bold();
                c.Item().PaddingTop(14).AlignCenter().Text("言語知識（文字・語彙・文法）・読解・聴解").FontSize(14).Bold();
                c.Item().AlignCenter().Text("Language Knowledge (Vocabulary / Grammar)・Reading・Listening").FontSize(8.5f);
                c.Item().PaddingTop(8).AlignCenter().Text("（140分）").FontSize(15).Bold();
                c.Item().PaddingTop(22).Border(1).Padding(12).Column(n =>
                {
                    n.Item().AlignCenter().Text("注　意").FontSize(14);
                    n.Item().AlignCenter().PaddingBottom(6).Text("Notes").FontSize(10);
                    foreach (var line in new[]
                    {
                        "1. 試験が始まるまで、この問題用紙を開けないでください。",
                        "2. 時間：文字・語彙 30分／文法・読解 70分／聴解 40分",
                        "3. 問題には解答番号の 1、2、3 … が付いています。解答は、解答用紙にある同じ番号のところにマークしてください。",
                        "4. この模擬試験は学習用に新しく作成したもので、実際の試験問題ではありません。",
                    }) n.Item().PaddingBottom(4).Text(line).FontFamily(Min, Ko).FontSize(10);
                });
                c.Item().PaddingTop(18).Border(0.8f).Padding(7).Text("受験番号  Examinee Registration Number").FontSize(8.5f);
                c.Item().PaddingTop(5).Border(0.8f).Padding(7).Text("名前  Name").FontSize(8.5f);
            });
        });
    }

    // 책은 빽빽하게: 問題 사이 쪽 넘김 대신 여백만\r
    static void Brk(ColumnDescriptor col) { if (BookMode) col.Item().Height(5, Unit.Millimetre); else col.Item().PageBreak(); }
    static void Gap(ColumnDescriptor col) { if (BookMode) col.Item().Height(4, Unit.Millimetre); else col.Item().PageBreak(); }

    // ── 영역별 본문 ──
    public static void Moji(IDocumentContainer d, JsonNode s, string no)
    {
        var m = s["moji"]!;
        Section(d, "言語知識（文字・語彙）", "文字語彙", col =>
        {
            Title(col, no, "言語知識（文字・語彙）", "30分");
            int n = 1;
            Instr(col, "問題１", "＿＿＿のことばの読み方として最もよいものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in m["p1"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            Instr(col, "問題２", "＿＿＿のことばを漢字で書くとき、最もよいものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in m["p2"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            Instr(col, "問題３", "（　　）に入れるのに最もよいものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in m["p3"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            Instr(col, "問題４", "＿＿＿に意味が最も近いものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in m["p4"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            Instr(col, "問題５", "つぎのことばの使い方として最もよいものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in m["p5"].A())
            {
                var k = n++;
                col.Item().ShowEntire().Column(c =>
                {
                    c.Item().Row(r =>
                    {
                        r.ConstantItem(13, Unit.Millimetre).Element(x => Num(x, $"{k}"));
                        r.RelativeItem().Text(q["w"].S()).FontSize(14).Bold();
                    });
                    Options(c, q["o"].Strs());
                });
            }
        });
    }

    public static int Bunpo(IDocumentContainer d, JsonNode s, string no)
    {
        var b = s["bunpo"]!;
        int n = 1;
        Section(d, "言語知識（文法）", "文法", col =>
        {
            Title(col, no, "言語知識（文法）", "文法・読解 70分");
            Instr(col, "問題１", "つぎの文の（　　）に入れるのに最もよいものを、１・２・３・４から一つえらびなさい。");
            foreach (var q in b["p1"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            Instr(col, "問題２", "つぎの文の　★　に入る最もよいものを、１・２・３・４から一つえらびなさい。");
            StarExample(col);
            foreach (var q in b["p2"].A())
            {
                int star = q["star"].I();
                var blanks = string.Join("　", Enumerable.Range(1, 4).Select(i => i == star ? "＿＿★＿＿" : "＿＿＿＿"));
                Question(col, $"{n++}", $"{q["pre"].S()}　{blanks}　{q["post"].S()}", q["o"].Strs());
            }
            Brk(col);
            var p3 = b["p3"]!;
            Instr(col, "問題３", $"つぎの文章を読んで、文章全体の内容を考えて、[{n}]から[{n + 3}]の中に入る最もよいものを、１・２・３・４から一つえらびなさい。".Replace("[", "（").Replace("]", "）"));
            col.Item().PaddingBottom(6).Text(p3["intro"].S());
            col.Item().Border(0.8f).PaddingVertical(12).PaddingHorizontal(14).Column(c =>
            {
                c.Item().AlignCenter().Text(p3["title"].S()).FontFamily(Goth).FontSize(13).Bold();
                c.Item().AlignRight().Text(p3["author"].S());
                c.Item().PaddingTop(6).Text(t => { t.DefaultTextStyle(x => x.LineHeight(1.95f)); Rich(t, p3["text"].S()); });
            });
            Brk(col);
            foreach (var q in p3["items"].A()) Question(col, $"{n++}", "", q["o"].Strs());
        });
        return 1 + b["p1"].A().Count() + b["p2"].A().Count() + b["p3"]!["items"].A().Count();
    }

    // ★ 문제 풀이 예시(자체 예문)
    static void StarExample(ColumnDescriptor col)
    {
        col.Item().PaddingBottom(14).BorderTop(0.6f).BorderBottom(0.6f).PaddingVertical(8).Column(c =>
        {
            c.Item().Text("（問題例）").FontFamily(Goth).FontSize(10.5f);
            c.Item().PaddingLeft(8).Text("あそこで　＿＿＿＿　＿＿＿＿　＿＿★＿＿　＿＿＿＿　人が山田さんです。");
            c.Item().PaddingLeft(8).Text("1　いる　　2　を　　3　本　　4　読んで");
            c.Item().PaddingTop(6).Text("（解答のしかた）").FontFamily(Goth).FontSize(10.5f);
            c.Item().PaddingLeft(8).Text("1．正しい答えはこうなります。").FontFamily(Goth).FontSize(10.5f);
            c.Item().PaddingLeft(16).PaddingVertical(4).Border(0.6f).Padding(6).Column(x =>
            {
                x.Item().Text("あそこで　＿＿＿＿　＿＿＿＿　＿＿★＿＿　＿＿＿＿　人が山田さんです。");
                x.Item().PaddingLeft(48).Text("3　本　　2　を　　4　読んで　1　いる");
            });
            c.Item().PaddingLeft(8).Text("2．★ に入る番号を解答用紙にマークします。　（例）①　②　③　●").FontFamily(Goth).FontSize(10.5f);
        });
    }

    public static void Dokkai(IDocumentContainer d, JsonNode s, string no, int n)
    {
        var dk = s["dokkai"]!;
        Section(d, "読解", "読解", col =>
        {
            Title(col, no, "読解", "文法・読解 70分");
            Instr(col, "問題４", "つぎの（１）から（４）の文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
            int k = 1;
            foreach (var t in dk["p4"].A())
            {
                if (k > 1) Gap(col);
                col.Item().PaddingTop(2).Text($"（{k++}）").FontFamily(Goth).Bold();
                if (t["lead"] != null) col.Item().PaddingTop(2).Text(t["lead"].S());
                if (t["box"] != null) Boxed(col, t["box"].S());
                if (t["text"] != null) Passage(col, t["text"].S());
                col.Item().PaddingTop(6);
                Question(col, $"{n++}", t["q"].S(), t["o"].Strs());
            }
            Brk(col);
            Instr(col, "問題５", "つぎの（１）と（２）の文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
            k = 1;
            foreach (var t in dk["p5"].A())
            {
                if (k > 1) Gap(col);
                col.Item().Text($"（{k++}）").FontFamily(Goth).Bold();
                Passage(col, t["text"].S());
                foreach (var q in t["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            }
            Brk(col);
            Instr(col, "問題６", "つぎの文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
            Passage(col, dk["p6"]!["text"].S());
            foreach (var q in dk["p6"]!["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Brk(col);
            var p7 = dk["p7"]!;
            Instr(col, "問題７", p7["lead"].S() + "答えは、１・２・３・４から最もよいものを一つえらびなさい。");
            foreach (var q in p7["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
            Boxed(col, p7["info"].S());
        });
    }

    public static void Chokai(IDocumentContainer d, JsonNode s, string no)
    {
        var ck = s["chokai"]!;
        Section(d, "聴解", "聴解", col =>
        {
            Title(col, no, "聴解", "40分");
            BigHead(col, "問題１", "問題１では、まず質問を聞いてください。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。");
            int i = 1;
            foreach (var q in ck["p1"].A()) Question(col, $"{i++}番", "", q["o"].Strs());
            Brk(col);
            BigHead(col, "問題２", "問題２では、まず質問を聞いてください。そのあと、問題用紙を見てください。読む時間があります。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。");
            i = 1;
            foreach (var q in ck["p2"].A()) Question(col, $"{i++}番", "", q["o"].Strs());
            Brk(col);
            BigHead(col, "問題３", "問題３では、問題用紙に何もいんさつされていません。この問題は、全体としてどんな内容かを聞く問題です。話の前に質問はありません。まず話を聞いてください。それから、質問とせんたくしを聞いて、１から４の中から、最もよいものを一つえらんでください。");
            col.Item().PaddingTop(6).Text("－メモ－").FontFamily(Goth).FontSize(10);
            Brk(col);
            BigHead(col, "問題４", "問題４では、えを見ながら質問を聞いてください。やじるし（➡）の人は何と言いますか。１から３の中から、最もよいものを一つえらんでください。");
            i = 1;
            foreach (var q in ck["p4"].A())
            {
                var k = i++;
                col.Item().ShowEntire().PaddingBottom(10).Row(r =>
                {
                    r.ConstantItem(16, Unit.Millimetre).Element(c => Num(c, $"{k}番"));
                    r.RelativeItem().Height(42, Unit.Millimetre).Svg(Scene.Svg(q["scene"]));
                });
            }
            Brk(col);
            BigHead(col, "問題５", "問題５では、問題用紙に何もいんさつされていません。まず文を聞いてください。それから、そのへんじを聞いて、１から３の中から、最もよいものを一つえらんでください。");
            col.Item().PaddingTop(6).Text("－メモ－").FontFamily(Goth).FontSize(10);
        });
    }

    // dir에 전체 문제지 + 영역별 4개 PDF를 만든다.
    public static void Build(JsonNode s, string no, string dir)
    {
        string F(string part) => Path.Combine(dir, $"N3模試_第{no}回_{part}.pdf");
        Document.Create(d =>
        {
            Cover(d, no);
            Moji(d, s, no);
            int n = Bunpo(d, s, no);
            Dokkai(d, s, no, n);
            Chokai(d, s, no);
        }).GeneratePdf(F("問題用紙"));
        Document.Create(d => Moji(d, s, no)).GeneratePdf(F("1_文字・語彙"));
        int start = 0;
        Document.Create(d => start = Bunpo(d, s, no)).GeneratePdf(F("2_文法"));
        Document.Create(d => Dokkai(d, s, no, start)).GeneratePdf(F("3_読解"));
        Document.Create(d => Chokai(d, s, no)).GeneratePdf(F("4_聴解"));
    }

    // ── 解答用紙: 실제 시험 같은 A4 가로 OMR 시트(수험번호 마킹, 생년월일, 로마자 이름, 타원 버블). 회마다 3장 ──
    //    단독 PDF는 A4 가로, 책에서는 A4 세로 쪽에 90° 돌려 넣는다. 그리는 영역은 둘 다 273×186mm.
    static (string label, int count, int opts)[] G(params (string, int, int)[] g) => g;

    public static void Sheet(IDocumentContainer d, JsonNode s, string no)
    {
        var m = s["moji"]!; var b = s["bunpo"]!; var dk = s["dokkai"]!; var ck = s["chokai"]!;
        int C(JsonNode? n) => n.A().Count();
        Omr(d, no, "げんごちしき（もじ・ごい）", "言語知識（文字・語彙）",
            G(("問題１", C(m["p1"]), 4), ("問題２", C(m["p2"]), 4), ("問題３", C(m["p3"]), 4), ("問題４", C(m["p4"]), 4), ("問題５", C(m["p5"]), 4)), false);
        Omr(d, no, "げんごちしき（ぶんぽう）・どっかい", "言語知識（文法）・読解",
            G(("問題１", C(b["p1"]), 4), ("問題２", C(b["p2"]), 4), ("問題３", C(b["p3"]!["items"]), 4),
              ("問題４", C(dk["p4"]), 4), ("問題５", dk["p5"].A().Sum(t => C(t["qs"])), 4), ("問題６", C(dk["p6"]!["qs"]), 4), ("問題７", C(dk["p7"]!["qs"]), 4)), false);
        Omr(d, no, "ちょうかい", "聴解",
            G(("問題１", C(ck["p1"]), 4), ("問題２", C(ck["p2"]), 4), ("問題３", C(ck["p3"]), 4), ("問題４", C(ck["p4"]), 3), ("問題５", C(ck["p5"]), 3)), true);
    }

    const float RowH = 5.2f, ColMaxH = 130, GroupW = 44;   // mm

    // 타원 버블(안에 숫자). filled=마크된 예시
    static void Bub(IContainer c, string digit, float w = 5.6f, float h = 3.5f, bool filled = false)
    {
        var box = c.Width(w, Unit.Millimetre).Height(h, Unit.Millimetre).CornerRadius(h * 1.4f).Border(0.6f);
        if (filled) box.Background(Colors.Black);
        else box.AlignCenter().AlignMiddle().Text(digit).FontFamily(Goth).FontSize(6).LineHeight(1f);
    }

    static void Omr(IDocumentContainer d, string no, string kana, string kanji, (string label, int count, int opts)[] groups, bool listening)
    {
        // 문제 묶음을 단에 차례로 채운다(묶음은 나누지 않음)
        int Rows((string label, int count, int opts) g) => g.count + 1 + (listening ? 1 : 0);
        var cols = new List<List<int>> { new() };
        float used = 0;
        for (int i = 0; i < groups.Length; i++)
        {
            float h = Rows(groups[i]) * RowH + 3.2f;   // 줄 + 아래 여백·테두리
            if (used > 0 && used + h > ColMaxH) { cols.Add([]); used = 0; }
            cols[^1].Add(i); used += h;
        }
        // 문항 번호: 청해는 문제마다 1부터, 나머지는 이어서
        var starts = new int[groups.Length];
        for (int i = 0, n = 1; i < groups.Length; i++) { starts[i] = listening ? 1 : n; n += groups[i].count; }

        void Body(IContainer root) => root.Width(272, Unit.Millimetre).Height(185, Unit.Millimetre).Column(c =>
        {
            c.Item().Height(30, Unit.Millimetre).Row(r =>
            {
                r.RelativeItem().Column(t =>
                {
                    t.Item().Text($"にほんごのうりょくしけん　かいとうようし　（模擬試験　第{int.Parse(no)}回）").FontFamily(Goth).FontSize(8.5f).LineHeight(1.2f);
                    t.Item().PaddingTop(2).Row(x =>
                    {
                        x.AutoItem().AlignBottom().Text("N3").FontFamily(Goth).FontSize(34).Bold().LineHeight(1f);
                        x.ConstantItem(4, Unit.Millimetre);
                        x.AutoItem().AlignBottom().Column(k =>
                        {
                            k.Item().Text(kanji).FontFamily(Goth).FontSize(8).LineHeight(1.2f);
                            k.Item().Text(kana).FontFamily(Goth).FontSize(15).Bold().LineHeight(1.2f);
                        });
                    });
                });
                r.ConstantItem(128, Unit.Millimetre).Element(Notes);
            });
            c.Item().PaddingTop(3).Row(r =>
            {
                r.ConstantItem(60, Unit.Millimetre).Column(left =>
                {
                    IdGrid(left);
                    left.Item().Height(4, Unit.Millimetre);
                    Dob(left);
                });
                r.ConstantItem(6, Unit.Millimetre);
                r.RelativeItem().Column(right =>
                {
                    NameRow(right);
                    right.Item().PaddingTop(4).Row(gr =>
                    {
                        foreach (var colIdx in cols)
                        {
                            gr.ConstantItem(GroupW, Unit.Millimetre).Column(cc =>
                            {
                                foreach (var gi in colIdx) Group(cc, groups[gi], starts[gi], listening);
                            });
                            gr.ConstantItem(8, Unit.Millimetre);
                        }
                    });
                });
            });
        });
        if (BookMode) d.Page(p =>
        {
            p.Size(A4Bleed);
            p.Margin(15, Unit.Millimetre);   // 재단선에서 12mm
            p.DefaultTextStyle(x => x.FontFamily(Goth, Ko).FontSize(8).LineHeight(1.2f));
            p.Content().AlignCenter().AlignMiddle().RotateLeft().Element(Body);
        });
        else d.Page(p =>
        {
            p.Size(PaperSize.Landscape());
            p.Margin(12, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(Goth, Ko).FontSize(8).LineHeight(1.2f));
            p.Content().Element(Body);
        });
    }

    static void Small(ColumnDescriptor c, string jp, string en)
    {
        c.Item().AlignCenter().Text(jp).FontFamily(Goth).FontSize(9).Bold().LineHeight(1.15f);
        c.Item().AlignCenter().PaddingBottom(1.5f, Unit.Millimetre).Text(en).FontFamily(Goth).FontSize(6.5f).LineHeight(1.1f);
    }

    // 수험번호: 쓰는 칸 + 0~9 버블 열
    static void IdGrid(ColumnDescriptor col)
    {
        const int n = 12;
        col.Item().Border(0.8f).Padding(2, Unit.Millimetre).Column(g =>
        {
            g.Item().Text("じゅけんばんごうを かいて、その したの マークらんに マークして ください。").FontFamily(Goth).FontSize(6.5f).LineHeight(1.2f);
            g.Item().PaddingBottom(1.5f, Unit.Millimetre).Text("Fill in your examinee registration number in this box, and then mark the circle for each digit of the number.").FontFamily(Goth).FontSize(5.5f).LineHeight(1.2f);
            Small(g, "じゅけんばんごう", "Examinee Registration Number");
            g.Item().Row(r => { for (int i = 0; i < n; i++) r.RelativeItem().Height(6, Unit.Millimetre).Border(0.6f); });
            for (int dgt = 0; dgt <= 9; dgt++)
            {
                var dd = dgt;
                g.Item().PaddingTop(0.55f, Unit.Millimetre).Row(r =>
                {
                    for (int i = 0; i < n; i++) r.RelativeItem().AlignCenter().Element(x => Bub(x, $"{dd}", 3.6f, 3.1f));
                });
            }
        });
    }

    // 생년월일: 쓰는 칸만(실제 시험처럼)
    static void Dob(ColumnDescriptor col) =>
        col.Item().Border(0.8f).Padding(2, Unit.Millimetre).Column(g =>
        {
            g.Item().Text("せいねんがっぴを かいて ください。").FontFamily(Goth).FontSize(6.5f).LineHeight(1.2f);
            g.Item().PaddingBottom(1.5f, Unit.Millimetre).Text("Fill in your date of birth in the box.").FontFamily(Goth).FontSize(5.5f).LineHeight(1.2f);
            Small(g, "せいねんがっぴ", "Date of Birth");
            g.Item().Row(r =>
            {
                foreach (var (h, span) in new[] { ("ねん  Year", 4), ("つき  Month", 2), ("ひ  Day", 2) })
                    r.RelativeItem(span).Border(0.6f).AlignCenter().Text(h).FontFamily(Goth).FontSize(6.5f).LineHeight(1.3f);
            });
            g.Item().Row(r => { for (int i = 0; i < 8; i++) r.RelativeItem().Height(7, Unit.Millimetre).Border(0.6f); });
        });

    // 로마자 이름 칸
    static void NameRow(ColumnDescriptor col)
    {
        col.Item().Text(t =>
        {
            t.DefaultTextStyle(x => x.FontFamily(Goth).FontSize(7.5f).LineHeight(1.2f));
            t.Span("あなたの なまえを ローマじで かいて ください。　　");
            t.Span("Please print in block letters.");
        });
        col.Item().PaddingTop(1).Row(r =>
        {
            r.ConstantItem(18, Unit.Millimetre).Border(0.8f).AlignCenter().AlignMiddle().Column(k =>
            {
                k.Item().AlignCenter().Text("なまえ").FontFamily(Goth).FontSize(7.5f).LineHeight(1.1f);
                k.Item().AlignCenter().Text("Name").FontFamily(Goth).FontSize(6.5f).LineHeight(1.1f);
            });
            for (int i = 0; i < 26; i++) r.RelativeItem().Height(8, Unit.Millimetre).BorderTop(0.8f).BorderBottom(0.8f).BorderRight(0.5f);
        });
    }

    static void Notes(IContainer c) =>
        c.Border(0.8f).Padding(2, Unit.Millimetre).Column(n =>
        {
            n.Item().Text("ちゅうい  Notes").FontFamily(Goth).FontSize(8).Bold().LineHeight(1.2f);
            n.Item().Row(r =>
            {
                r.RelativeItem().Column(x =>
                {
                    x.Item().Text("1. くろい えんぴつ（HB、No.2）で かいて ください。").FontSize(6.5f);
                    x.Item().Text("   Use a black medium soft (HB or No.2) pencil.").FontSize(5.5f);
                    x.Item().Text("2. かきなおす ときは、けしゴムで きれいに けして ください。").FontSize(6.5f);
                    x.Item().Text("   Erase any unintended marks completely.").FontSize(5.5f);
                });
                r.ConstantItem(3, Unit.Millimetre);
                r.RelativeItem().Column(x =>
                {
                    x.Item().Text("3. きたなく したり、おったり しないで ください。").FontSize(6.5f);
                    x.Item().Text("   Do not soil or bend this sheet.").FontSize(5.5f);
                    x.Item().Text("4. マークれい  Marking Examples").FontSize(6.5f);
                    x.Item().PaddingTop(1).Row(e =>
                    {
                        e.RelativeItem().Border(0.5f).Column(k =>
                        {
                            k.Item().AlignCenter().Text("よい れい  Correct").FontSize(5.5f);
                            k.Item().AlignCenter().PaddingBottom(1).Element(b => Bub(b, "", 4.6f, 3.1f, true));
                        });
                        e.RelativeItem(2).Border(0.5f).Column(k =>
                        {
                            k.Item().AlignCenter().Text("わるい れい  Incorrect").FontSize(5.5f);
                            k.Item().AlignCenter().Text("⊘  ⊙  ◐  ○  ⊗").FontFamily(Goth, Ko).FontSize(8).LineHeight(1f);
                        });
                    });
                });
            });
        });

    static void Group(ColumnDescriptor col, (string label, int count, int opts) g, int start, bool listening)
    {
        col.Item().PaddingBottom(2.5f, Unit.Millimetre).Border(0.8f).Column(c =>
        {
            c.Item().Height(RowH, Unit.Millimetre).Background(Colors.Grey.Lighten3).BorderBottom(0.8f).AlignCenter().AlignMiddle()
             .Text(g.label.Replace("問題", "問　題　")).FontFamily(Goth).FontSize(9).Bold().LineHeight(1f);
            void Line(string num, int filled)
            {
                c.Item().Height(RowH, Unit.Millimetre).BorderBottom(0.3f).Row(r =>
                {
                    r.ConstantItem(9, Unit.Millimetre).BorderRight(0.6f).AlignCenter().AlignMiddle().Text(num).FontFamily(Goth).FontSize(8).Bold().LineHeight(1f);
                    for (int k = 1; k <= 4; k++)
                    {
                        var kk = k;
                        if (k > g.opts) { r.RelativeItem(); continue; }
                        r.RelativeItem().AlignCenter().AlignMiddle().Element(x => Bub(x, $"{kk}", filled: kk == filled));
                    }
                });
            }
            if (listening) Line("れい", 2);
            for (int i = 0; i < g.count; i++) Line($"{start + i}", 0);
        });
    }

    public static void BuildSheet(JsonNode s, string no, string path) =>
        Document.Create(d => Sheet(d, s, no)).GeneratePdf(path);

    public static void BuildAnswers(JsonNode s, string no, string path)
    {
        Document.Create(d =>
        {
            d.Page(p =>
            {
                p.Size(PageSizes.A4);
                p.Margin(16, Unit.Millimetre);
                p.DefaultTextStyle(x => x.FontFamily(Min, Ko).FontSize(10.5f).LineHeight(1.5f));
                p.Header().PaddingBottom(6).BorderBottom(0.6f).Text($"N3 模擬試験 第{int.Parse(no)}回　解答・聴解スクリプト・単語").FontFamily(Goth).FontSize(10);
                p.Content().Column(col => AnswerBody(col, s, no, true, true));
                p.Footer().AlignCenter().Text(t => t.CurrentPageNumber());
            });
        }).GeneratePdf(path);
    }

    // 정답표 + 청해 스크립트 (+ 단어장)
    public static void AnswerBody(ColumnDescriptor col, JsonNode s, string no, bool vocab, bool breaks)
    {
        var ck = s["chokai"]!;
        {
            {
                {
                    void Key(string title, IEnumerable<(string label, int ans)> items)
                    {
                        if (!breaks)
                        {
                            // 책: 한 줄로 이어 쓰기  1 ③　2 ①　…
                            col.Item().PaddingTop(3).Text(t =>
                            {
                                t.DefaultTextStyle(x => x.FontFamily(Goth, Ko).FontSize(8).LineHeight(1.45f));
                                t.Span(title + "　").Bold();
                                foreach (var (l, a) in items) { t.Span($"{l} "); t.Span(Circ2[a] + "　"); }
                            });
                            return;
                        }
                        col.Item().PaddingTop(8).Text(title).FontFamily(Goth).Bold();
                        col.Item().Table(tb =>
                        {
                            tb.ColumnsDefinition(cd => { for (int i = 0; i < 10; i++) cd.RelativeColumn(); });
                            foreach (var (l, a) in items)
                                tb.Cell().Border(0.4f).Padding(2).AlignCenter().Text($"{l}  →  {a}").FontSize(9);
                        });
                    }
                    var m = s["moji"]!;
                    var mi = new[] { "p1", "p2", "p3", "p4", "p5" }.SelectMany(p => m[p].A()).Select((q, i) => ($"{i + 1}", q["a"].I()));
                    Key("言語知識（文字・語彙）", mi);
                    var bq = s["bunpo"]!["p1"].A().Select(q => q["a"].I())
                        .Concat(s["bunpo"]!["p2"].A().Select(q => q["order"].A().Select(x => x.I()).ElementAt(q["star"].I() - 1)))
                        .Concat(s["bunpo"]!["p3"]!["items"].A().Select(q => q["a"].I()))
                        .Concat(s["dokkai"]!["p4"].A().Select(q => q["a"].I()))
                        .Concat(s["dokkai"]!["p5"].A().SelectMany(t => t["qs"].A()).Select(q => q["a"].I()))
                        .Concat(s["dokkai"]!["p6"]!["qs"].A().Select(q => q["a"].I()))
                        .Concat(s["dokkai"]!["p7"]!["qs"].A().Select(q => q["a"].I()));
                    Key("言語知識（文法）・読解", bq.Select((a, i) => ($"{i + 1}", a)));
                    foreach (var (p, label) in new[] { ("p1", "問題１"), ("p2", "問題２"), ("p3", "問題３"), ("p4", "問題４"), ("p5", "問題５") })
                        Key("聴解 " + label, ck[p].A().Select((q, i) => ($"{i + 1}番", q["a"].I())));

                    if (breaks) col.Item().PageBreak();
                    col.Item().PaddingTop(breaks ? 0 : 6).Text("聴解スクリプト").FontFamily(Goth).FontSize(breaks ? 13 : 9.5f).Bold();
                    foreach (var (kind, line) in Audio.Script(s))
                    {
                        if (kind == "pause" || kind == "chime") continue;
                        if (kind == "N" && (line.StartsWith("問題") && line.Length <= 4))
                        { col.Item().PaddingTop(breaks ? 10 : 4).Text(line).FontFamily(Goth).FontSize(breaks ? 10.5f : 8.5f).Bold(); continue; }
                        var who = kind switch { "M" => "男：", "F" => "女：", "M2" => "男２：", "F2" => "女２：", _ => "" };
                        col.Item().PaddingLeft(kind == "N" ? 0 : (breaks ? 10 : 6)).Text(who + line).FontSize(breaks ? 10 : 8).LineHeight(breaks ? 1.5f : 1.4f);
                    }

                    if (!vocab) return;
                    if (breaks) col.Item().PageBreak();
                    col.Item().PaddingTop(breaks ? 0 : 14).Text("単語リスト（단어장）").FontFamily(Goth).FontSize(13).Bold();
                    col.Item().PaddingTop(6).Table(tb =>
                    {
                        tb.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(4); cd.RelativeColumn(6); });
                        foreach (var h in new[] { "単語", "読み方", "뜻" })
                            tb.Cell().Background(Colors.Grey.Lighten3).Border(0.4f).Padding(3).Text(h).FontFamily(Goth, Ko).Bold();
                        foreach (var v in s["vocab"].A())
                            foreach (var cell in v.Strs())
                                tb.Cell().Border(0.4f).Padding(3).Text(cell);
                    });
                }
            }
        }
    }
}

static class Qr
{
    public static string AudioUrl(string no) =>
        $"https://cdn.jsdelivr.net/gh/ssayuz/jlptn3@main/{no}/" + Uri.EscapeDataString($"N3模試_第{no}回_聴解.mp3");

    public static string Svg(string text)
    {
        using var g = new QRCoder.QRCodeGenerator();
        var m = g.CreateQrCode(text, QRCoder.QRCodeGenerator.ECCLevel.M).ModuleMatrix;
        int n = m.Count;
        var sb = new StringBuilder($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {n} {n}\" width=\"{n}\" height=\"{n}\"><rect width=\"{n}\" height=\"{n}\" fill=\"#fff\"/>");
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
                if (m[y][x]) sb.Append($"<rect x=\"{x}\" y=\"{y}\" width=\"1.03\" height=\"1.03\"/>");
        return sb.Append("</svg>").ToString();
    }
}

// 15회를 한 권으로(A4, 도련 포함 216×303). 각 회는 오른쪽 면에서 시작. 겉표지는 만들지 않음(사용자 샘플 대기).
static class Book
{
    const string Kr = "Noto Serif KR", Min = "Yu Mincho", Goth = "MS Gothic";


    static int Count(Action<IDocumentContainer> a)
    {
        var pdf = Document.Create(a).GeneratePdf();
        return System.Text.RegularExpressions.Regex.Matches(Encoding.Latin1.GetString(pdf), @"/Type\s*/Page\b").Count;
    }

    static void Blank(IDocumentContainer d) => d.Page(p => { p.Size(Paper.A4Bleed); p.Content(); });

    static string Title = "", Vol = "", Range = "";

    // 5회씩 3권
    public static void Build(List<(string no, JsonNode set)> all, string dir)
    {
        int v = 1;
        foreach (var part in all.Chunk(5))
        {
            Vol = $"{v}권";
            Range = $"제{int.Parse(part[0].no)}~{int.Parse(part[^1].no)}회";
            Title = $"JLPT N3 실전 모의고사 {Vol}";
            BuildVolume(part.ToList(), Path.Combine(dir, $"N3모의고사_{v}권_내지_A4.pdf"));
            v++;
        }
    }

    static void BuildVolume(List<(string no, JsonNode set)> sets, string path)
    {
        Paper.BookMode = true;
        var chunks = new List<Action<IDocumentContainer>> { d => Front(d, sets) };
        foreach (var (no, set) in sets) chunks.Add(d => SetPages(d, no, set));
        chunks.Add(d => Answers(d, sets));
        var counts = chunks.Select((c, i) =>
        {
            try { return Count(c); }
            catch (Exception e) { throw new Exception($"book chunk {i} 실패", e); }
        }).ToList();

        Document.Create(d =>
        {
            for (int i = 0; i < chunks.Count; i++)
            {
                chunks[i](d);
                if (counts[i] % 2 == 1 && i < chunks.Count - 1) Blank(d);
            }
            // 판권은 왼쪽(짝수) 면 → 전체 쪽수도 짝수
            int sofar = counts.Sum() + counts.Take(counts.Count - 1).Count(c => c % 2 == 1);
            if (sofar % 2 == 0) Blank(d);
            Colophon(d);
        }).GeneratePdf(path);
        Console.WriteLine($"[book] {path}  ({counts.Sum() + counts.Take(counts.Count - 1).Count(c => c % 2 == 1) + 1}쪽 예상)");
    }

    static void SetPages(IDocumentContainer d, string no, JsonNode s)
    {
        Paper.BookNo = no;
        Paper.Cover(d, no);
        Paper.Moji(d, s, no);
        int n = Paper.Bunpo(d, s, no);
        Paper.Dokkai(d, s, no, n);
        Paper.Chokai(d, s, no);
        Paper.Sheet(d, s, no);
    }

    static void KrPage(IDocumentContainer d, string head, Action<ColumnDescriptor> body) =>
        Paper.BookPage(d, head, null, head.Length > 0, body, Kr, 11);

    static void Front(IDocumentContainer d, List<(string no, JsonNode set)> sets)
    {
        // 1 속표지
        KrPage(d, "", c =>
        {
            c.Item().PaddingTop(70, Unit.Millimetre).AlignCenter().Text("JLPT N3").FontFamily(Goth).FontSize(40).Bold();
            c.Item().PaddingTop(6).AlignCenter().Text($"실전 모의고사 {Vol}").FontSize(26).Bold();
            c.Item().PaddingTop(4).AlignCenter().Text(Range).FontSize(16);
            c.Item().PaddingTop(14).AlignCenter().Text("문자·어휘 · 문법 · 독해 · 청해 · 답안지 · 정답과 청해 스크립트").FontSize(11);
            c.Item().PaddingTop(4).AlignCenter().Text("청해 음성 QR 수록").FontSize(11);
            c.Item().PaddingTop(60, Unit.Millimetre).AlignCenter().Text("ssayuza일본어").FontSize(14).Bold();
        });
        Blank(d);
        // 3 브랜드 소개
        KrPage(d, "", c =>
        {
            c.Item().PaddingTop(30, Unit.Millimetre).Text("생각하는 공부, 이어지는 배움").FontSize(20).Bold();
            c.Item().PaddingTop(18).Text("ssayuza는 ‘연합’을 뜻하는 러시아어 Союз(ssayuz)에서 왔습니다. 과목과 과목, 책과 학습자를 하나로 잇는다는 뜻을 담았습니다. 한국어로 읽으면 ‘사유자(思惟者)’, 곧 생각하는 사람이 됩니다. 외우기보다 이해하고, 이해한 것을 스스로 꺼내 쓰는 공부를 지향합니다.").LineHeight(1.9f);
            c.Item().PaddingTop(22).Text("편집 원칙").FontSize(13).Bold();
            foreach (var (h, t) in new[]
            {
                ("하나. 실제 시험과 같은 틀", "문항 수, 문제 유형, 시간 배분, 답안지까지 실제 N3 시험과 같은 구성으로 만들었습니다."),
                ("둘. 모두 새로 쓴 문제", "기출 문제를 옮기지 않고, N3 수준의 어휘와 문법으로 모든 문제를 새로 썼습니다."),
                ("셋. 풀고 나서 다시 보는 책", "정답과 청해 스크립트를 책 뒤에 모아, 틀린 문제를 소리와 글로 다시 확인할 수 있게 했습니다."),
            })
            {
                c.Item().PaddingTop(10).Text(h).Bold();
                c.Item().PaddingLeft(8).Text(t).LineHeight(1.8f);
            }
            c.Item().PaddingTop(26).Text("ssayuza일본어 · ssayuza영어 · ssayuza수학").FontSize(10).FontColor(Colors.Grey.Darken2);
        });
        // 4 구성과 사용법
        KrPage(d, "이 책의 구성과 사용법", c =>
        {
            c.Item().Text("이 책의 구성과 사용법").FontSize(18).Bold();
            c.Item().PaddingTop(14).Text($"이 책에는 JLPT N3 모의고사 {Range} 5회분이 들어 있습니다(전 3권, 모두 15회). 한 회는 실제 시험과 같이 다음 순서로 되어 있습니다.").LineHeight(1.8f);
            c.Item().PaddingTop(10).Table(tb =>
            {
                tb.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(2); cd.RelativeColumn(5); });
                foreach (var h in new[] { "영역", "시간", "문항" })
                    tb.Cell().Background(Colors.Grey.Lighten3).Border(0.5f).Padding(5).Text(h).Bold();
                foreach (var row in new[]
                {
                    ("언어지식(문자·어휘)", "30분", "문제1~5, 35문항"),
                    ("언어지식(문법)·독해", "70분", "문법 문제1~3, 23문항 / 독해 문제4~7, 16문항"),
                    ("청해", "약 40분", "문제1~5, 28문항"),
                })
                {
                    tb.Cell().Border(0.5f).Padding(5).Text(row.Item1);
                    tb.Cell().Border(0.5f).Padding(5).Text(row.Item2);
                    tb.Cell().Border(0.5f).Padding(5).Text(row.Item3);
                }
            });
            c.Item().PaddingTop(18).Text("푸는 방법").FontSize(13).Bold();
            foreach (var t in new[]
            {
                "1. 각 회 첫 쪽의 QR 코드를 스마트폰으로 찍으면 그 회의 청해 음성(MP3)이 바로 재생됩니다. 시험 전에 음성이 나오는지 먼저 확인하세요.",
                "2. 시간을 재며 문자·어휘 → 문법·독해 → 청해 순서로 한 번에 풉니다. 청해는 음성을 멈추지 말고 끝까지 들으세요.",
                "3. 답은 각 회 끝에 있는 답안지에 마크합니다. 답안지는 복사해서 여러 번 쓸 수 있습니다.",
                "4. 책 뒤의 ‘정답과 청해 스크립트’로 채점하고, 틀린 청해 문제는 스크립트를 보며 다시 들어 봅니다.",
            }) c.Item().PaddingTop(6).Text(t).LineHeight(1.8f);
            c.Item().PaddingTop(18).Text("합격 기준").FontSize(13).Bold();
            c.Item().PaddingTop(6).Text("N3는 180점 만점에 종합 95점 이상이고, 언어지식(문자·어휘·문법), 독해, 청해 세 영역이 각각 60점 만점에 19점 이상이어야 합격합니다. 모의고사에서는 영역마다 정답률 60% 이상을 목표로 삼으세요.").LineHeight(1.8f);
            c.Item().PaddingTop(18).Text("음성과 PDF 자료: github.com/ssayuz/jlptn3").FontSize(10);
            c.Item().PaddingTop(4).Text("이 책의 문제는 모두 학습용으로 새로 만든 것이며, 실제 JLPT 시험 문제가 아닙니다.").FontSize(10).FontColor(Colors.Grey.Darken2);
        });
        // 5 차례
        KrPage(d, "차례", c =>
        {
            c.Item().Text("차례").FontSize(18).Bold();
            c.Item().PaddingTop(16);
            foreach (var (no, _) in sets)
                TocLine(c, $"제{int.Parse(no)}회 모의고사", $"set{no}");
            TocLine(c, "정답과 청해 스크립트", "answers");
        });
        Blank(d);
    }

    static void TocLine(ColumnDescriptor c, string label, string section) =>
        c.Item().SectionLink(section).PaddingVertical(5).BorderBottom(0.4f).BorderColor(Colors.Grey.Lighten1).Row(r =>
        {
            r.RelativeItem().Text(label).FontSize(12);
            r.AutoItem().Text(t => { t.DefaultTextStyle(x => x.FontFamily(Goth).FontSize(12)); t.BeginPageNumberOfSection(section); });
        });

    static void Answers(IDocumentContainer d, List<(string no, JsonNode set)> sets)
    {
        KrPage(d, "", c =>
        {
            c.Item().Section("answers").PaddingTop(90, Unit.Millimetre).AlignCenter().Text("정답과 청해 스크립트").FontSize(26).Bold();
            c.Item().PaddingTop(10).AlignCenter().Text("解答・聴解スクリプト").FontFamily(Min).FontSize(14);
        });
        Blank(d);
        // 2단으로 이어서(회마다 새 쪽 넘김 없음)
        Paper.BookPage(d, "정답・聴解スクリプト", null, true, c =>
        {
            c.Item().MultiColumn(mc =>
            {
                mc.Columns(2);
                mc.Spacing(7, Unit.Millimetre);
                mc.Content().Column(col =>
                {
                    foreach (var (no, set) in sets)
                    {
                        col.Item().PaddingTop(6).PaddingBottom(2).BorderBottom(1f)
                           .Text($"第{int.Parse(no)}回　解答・聴解スクリプト").FontFamily(Goth).FontSize(11).Bold();
                        Paper.AnswerBody(col, set, no, false, false);
                    }
                });
            });
        }, Min, 8.5f);
    }

    static void Colophon(IDocumentContainer d) =>
        KrPage(d, "", c =>
        {
            c.Item().PaddingTop(150, Unit.Millimetre).Width(110, Unit.Millimetre).BorderTop(0.8f).PaddingTop(8).Column(k =>
            {
                k.Item().Text(Title).FontSize(13).Bold();
                k.Item().PaddingTop(8).Text("1판 1쇄 발행　20　년　월　일").FontSize(9.5f);
                k.Item().PaddingTop(8).Text("지은이　ssayuza일본어").FontSize(9.5f);
                k.Item().Text("펴낸이　한건희").FontSize(9.5f);
                k.Item().Text("펴낸곳　주식회사 부크크").FontSize(9.5f);
                k.Item().Text("출판사등록　2014.07.15.(제2014-16호)").FontSize(9.5f);
                k.Item().Text("주소　서울특별시 금천구 가산디지털1로 119 SK트윈타워 A동 305호").FontSize(9.5f);
                k.Item().Text("전화　1670-8316　이메일　info@bookk.co.kr").FontSize(9.5f);
                k.Item().Text("ISBN").FontSize(9.5f);
                k.Item().Text("www.bookk.co.kr").FontSize(9.5f);
                k.Item().PaddingTop(4).Text("© ssayuza일본어 2026").FontSize(9.5f);
                k.Item().PaddingTop(8).Text("이 책의 문제는 모두 새로 만든 것으로, 실제 JLPT 시험 문제가 아닙니다. 이 책의 내용을 허락 없이 복제하거나 옮겨 실을 수 없습니다. 답안지는 개인 학습과 수업용으로 복사할 수 있습니다.").FontSize(8.5f).LineHeight(1.7f);
            });
        });
}

static class Scene
{
    // scene: ["F","M","ラベル"] → 왼쪽 인물, 오른쪽 인물, 가운데 물건 표지. 화살표는 첫 번째 인물.
    public static string Svg(JsonNode? sc)
    {
        var a = sc.Strs();
        string left = a.ElementAtOrDefault(0) ?? "F", right = a.ElementAtOrDefault(1) ?? "M", label = a.ElementAtOrDefault(2) ?? "";
        var sb = new StringBuilder("<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 400 150'>");
        sb.Append("<rect x='1' y='1' width='398' height='148' fill='none' stroke='#000' stroke-width='1.2'/>");
        Person(sb, 110, left); Person(sb, 290, right);
        sb.Append("<path d='M110 8 L110 26 M102 18 L110 28 L118 18' stroke='#000' stroke-width='3' fill='none'/>");
        if (label.Length > 0)
        {
            int w = 18 * label.Length + 20;
            sb.Append($"<rect x='{200 - w / 2}' y='92' width='{w}' height='30' fill='#fff' stroke='#000'/>");
            sb.Append($"<text x='200' y='113' font-size='16' text-anchor='middle' font-family='MS Gothic'>{System.Security.SecurityElement.Escape(label)}</text>");
        }
        sb.Append("</svg>");
        return sb.ToString();
    }
    static void Person(StringBuilder sb, int x, string kind)
    {
        sb.Append($"<circle cx='{x}' cy='50' r='16' fill='#fff' stroke='#000' stroke-width='2'/>");
        if (kind.StartsWith("F"))
            sb.Append($"<path d='M{x - 17} 52 Q{x} 18 {x + 17} 52 L{x + 19} 70 L{x + 12} 58 Q{x} 34 {x - 12} 58 L{x - 19} 70 Z' fill='#444'/>" +
                      $"<path d='M{x - 22} 140 L{x - 14} 74 L{x + 14} 74 L{x + 22} 140 Z' fill='#fff' stroke='#000' stroke-width='2'/>");
        else
            sb.Append($"<path d='M{x - 16} 46 Q{x} 22 {x + 16} 46 Q{x} 36 {x - 16} 46 Z' fill='#444'/>" +
                      $"<rect x='{x - 16}' y='72' width='32' height='68' rx='6' fill='#fff' stroke='#000' stroke-width='2'/>");
    }
}

static class Audio
{
    // 목소리: N 해설(여), F 여자, M 남자, F2/M2 다른 사람
    public static Dictionary<string, (string voice, string rate, string pitch)> Voices = new()
    {
        // 자연음: 피치는 건드리지 않는다(사용자 선택). 해설은 조금 느리게만.
        ["N"] = ("ja-JP-NanamiNeural", "-8%", "+0Hz"),
        ["NM"] = ("ja-JP-KeitaNeural", "-8%", "+0Hz"),
        ["F"] = ("ja-JP-NanamiNeural", "+0%", "+0Hz"),
        ["F2"] = ("ja-JP-NanamiNeural", "+0%", "+0Hz"),
        ["M"] = ("ja-JP-KeitaNeural", "+0%", "+0Hz"),
        ["M2"] = ("ja-JP-KeitaNeural", "+0%", "+0Hz"),
    };
    public static double PauseAnswerP12 = 12, PauseRead = 20, PauseShort = 8, Gap = 0.5;

    static readonly string[] Instr =
    [
        "問題１では、まず質問を聞いてください。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。",
        "問題２では、まず質問を聞いてください。そのあと、問題用紙を見てください。読む時間があります。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。",
        "問題３では、問題用紙に何もいんさつされていません。この問題は、全体としてどんな内容かを聞く問題です。話の前に質問はありません。まず話を聞いてください。それから、質問とせんたくしを聞いて、１から４の中から、最もよいものを一つえらんでください。",
        "問題４では、えを見ながら質問を聞いてください。やじるしの人は何と言いますか。１から３の中から、最もよいものを一つえらんでください。",
        "問題５では、問題用紙に何もいんさつされていません。まず文を聞いてください。それから、そのへんじを聞いて、１から３の中から、最もよいものを一つえらんでください。",
    ];

    public static List<(string kind, string text)> Script(JsonNode s)
    {
        var ck = s["chokai"]!;
        var L = new List<(string, string)>();
        void P(double sec) => L.Add(("pause", sec.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        void Lines(JsonNode q) { foreach (var l in q["lines"].A()) { L.Add((l[0].S(), l[1].S())); P(Gap); } }
        L.Add(("chime", "")); P(1);
        foreach (var t in new[] { "まだ、問題用紙を開けないでください。", "音がよく聞こえないときは、手をあげてください。", "日本語能力試験、模擬試験、Ｎ３、聴解。", "これから、Ｎ３の聴解試験を始めます。", "メモをとってもいいです。", "問題用紙を開けてください。", "問題用紙のページがないときは、手をあげてください。", "問題がよく見えないときも、手をあげてください。いつでもいいです。" })
        { L.Add(("N", t)); P(1.5); }
        string[] keys = ["p1", "p2", "p3", "p4", "p5"];
        for (int pi = 0; pi < 5; pi++)
        {
            L.Add(("N", $"問題{pi + 1}")); P(1);
            L.Add(("N", Instr[pi])); P(1); L.Add(("N", "では、始めます。")); P(2);
            int n = 1;
            foreach (var q in ck[keys[pi]].A())
            {
                L.Add(("NM", $"{n++}番")); P(1);
                switch (pi)
                {
                    case 0:
                    case 1:
                        L.Add(("N", q["intro"].S() + q["q"].S())); P(pi == 1 ? PauseRead : 1);
                        Lines(q);
                        L.Add(("N", q["q"].S())); P(PauseAnswerP12);
                        break;
                    case 2:
                        L.Add(("N", q["intro"].S())); P(1);
                        Lines(q);
                        L.Add(("N", q["q"].S())); P(1);
                        int k = 1;
                        foreach (var o in q["o"].Strs()) { L.Add(("N", $"{k++}、{o}")); P(1); }
                        P(PauseShort);
                        break;
                    case 3:
                        L.Add(("N", q["sit"].S())); P(1);
                        k = 1;
                        foreach (var o in q["o"].Strs()) { L.Add(("N", $"{k++}")); P(0.4); L.Add((q["sp"].S(), o)); P(1); }
                        P(PauseShort);
                        break;
                    case 4:
                        L.Add((q["sp"].S(), q["s"].S())); P(1);
                        k = 1;
                        foreach (var o in q["o"].Strs()) { L.Add(("N", $"{k++}")); P(0.4); L.Add((q["rp"].S(), o)); P(1); }
                        P(PauseShort);
                        break;
                }
            }
        }
        L.Add(("N", "これで聴解試験を終わります。")); P(1);
        L.Add(("chime", ""));
        return L;
    }

    const int SR = 24000;

    public static void Build(JsonNode s, string no, string mp3, string cache)
    {
        Directory.CreateDirectory(cache);
        var script = Script(s);
        var jobs = script.Where(x => Voices.ContainsKey(x.kind)).Select(x => (x.kind, x.text)).Distinct().ToList();
        string FileFor(string kind, string text)
        {
            var (v, r, p) = Voices[kind];
            var h = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes($"{v}|{r}|{p}|{text}")))[..16];
            return Path.Combine(cache, h + ".mp3");
        }
        int done = 0;
        Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = 6 }, j =>
        {
            var f = FileFor(j.kind, j.text);
            for (int t = 0; t < 4 && !(File.Exists(f) && new FileInfo(f).Length > 1000); t++)
            {
                var (v, r, p) = Voices[j.kind];
                Run("edge-tts", ["--voice", v, $"--rate={r}", $"--pitch={p}", "--text", j.text, "--write-media", f]);
            }
            if (!File.Exists(f)) throw new Exception("TTS 실패: " + j.text);
            var d = Interlocked.Increment(ref done);
            if (d % 25 == 0) Console.WriteLine($"  TTS {d}/{jobs.Count}");
        });
        var pcm = new List<short>();
        void Silence(double sec) => pcm.AddRange(new short[(int)(sec * SR)]);
        foreach (var (kind, text) in script)
        {
            if (kind == "pause") Silence(double.Parse(text, System.Globalization.CultureInfo.InvariantCulture));
            else if (kind == "chime") pcm.AddRange(Chime());
            else pcm.AddRange(Decode(FileFor(kind, text)));
        }
        var wav = Path.Combine(cache, $"set{no}.wav");
        WriteWav(wav, pcm);
        Run("ffmpeg", ["-y", "-v", "error", "-i", wav, "-ac", "1", "-b:a", "64k", mp3]);
        File.Delete(wav);
        Console.WriteLine($"  聴解 {pcm.Count / (double)SR / 60:F1}분");
    }

    static short[] Chime()
    {
        var r = new List<short>();
        foreach (var (f, len) in new[] { (880.0, 0.35), (660.0, 0.5) })
            for (int i = 0; i < len * SR; i++)
            {
                double t = i / (double)SR, env = Math.Exp(-4 * t);
                r.Add((short)(9000 * env * Math.Sin(2 * Math.PI * f * t)));
            }
        return r.ToArray();
    }

    static short[] Decode(string f)
    {
        var psi = new ProcessStartInfo("ffmpeg", ["-v", "error", "-i", f, "-ac", "1", "-ar", SR.ToString(), "-f", "s16le", "-"])
        { RedirectStandardOutput = true, UseShellExecute = false };
        using var p = Process.Start(psi)!;
        using var ms = new MemoryStream();
        p.StandardOutput.BaseStream.CopyTo(ms);
        p.WaitForExit();
        var b = ms.ToArray();
        var r = new short[b.Length / 2];
        Buffer.BlockCopy(b, 0, r, 0, r.Length * 2);
        return r;
    }

    static void WriteWav(string path, List<short> pcm)
    {
        using var w = new BinaryWriter(File.Create(path));
        int bytes = pcm.Count * 2;
        w.Write("RIFF"u8); w.Write(36 + bytes); w.Write("WAVE"u8); w.Write("fmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(SR); w.Write(SR * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(bytes);
        foreach (var v in pcm) w.Write(v);
    }

    static void Run(string exe, string[] a)
    {
        var psi = new ProcessStartInfo(exe, a) { UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); var err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        if (p.ExitCode != 0 && exe == "ffmpeg") throw new Exception(err);
    }
}



