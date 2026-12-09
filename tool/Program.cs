// N3 모의고사 빌더: sets/NN.json → NN/문제지 PDF, 청해 MP3, 해답 PDF
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

QuestPDF.Settings.License = LicenseType.Community;
foreach (var font in new[] { "yumin.ttf", "yumindb.ttf", "msgothic.ttc", "malgun.ttf", "malgunbd.ttf" })
    QuestPDF.Drawing.FontManager.RegisterFont(File.OpenRead(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), font)));
var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../.."));
var only = args.Where(a => !a.StartsWith("-")).ToHashSet();
bool noAudio = args.Contains("--no-audio");
foreach (var f in Directory.GetFiles(Path.Combine(root, "sets"), "*.json").OrderBy(x => x))
{
    var no = Path.GetFileNameWithoutExtension(f);
    if (only.Count > 0 && !only.Contains(no)) continue;
    var set = JsonNode.Parse(File.ReadAllText(f))!;
    Check.Run(set, no);
    if (int.Parse(no) >= 9) Balance.Run(set, no);
    Console.WriteLine($"[{no}] 정답 분포 " + string.Join(" ", Check.AllChoice(set).GroupBy(q => q["a"].I()).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
    var dir = Directory.CreateDirectory(Path.Combine(root, no)).FullName;
    Paper.Build(set, no, Path.Combine(dir, $"N3模試_第{no}回_問題用紙.pdf"));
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

    static void Num(IContainer c, string n) =>
        c.Width(9, Unit.Millimetre).Height(6, Unit.Millimetre).Border(0.8f).AlignCenter().AlignMiddle()
         .Text(n).FontFamily(Goth).FontSize(10);

    static void Options(ColumnDescriptor col, string[] o)
    {
        int max = o.Max(x => x.Length);
        int cols = max <= 7 ? 4 : max <= 16 ? 2 : 1;
        col.Item().PaddingLeft(12, Unit.Millimetre).PaddingTop(2).PaddingBottom(6).Table(tb =>
        {
            tb.ColumnsDefinition(cd => { for (int i = 0; i < cols; i++) cd.RelativeColumn(); });
            for (int i = 0; i < o.Length; i++)
            {
                var opt = o[i];
                tb.Cell().PaddingBottom(2).Text(t => { t.Span($"{i + 1}  ").FontFamily(Goth); Rich(t, opt); });
            }
        });
    }

    static void Question(ColumnDescriptor col, string n, string q, string[] o)
    {
        col.Item().Row(r =>
        {
            r.ConstantItem(12, Unit.Millimetre).Element(c => Num(c, n));
            r.RelativeItem().PaddingTop(1).Text(t => Rich(t, q));
        });
        Options(col, o);
    }

    static void Instr(ColumnDescriptor col, string label, string text) =>
        col.Item().PaddingTop(6).PaddingBottom(8).Text(t =>
        {
            t.Span(label + "　").FontFamily(Goth).Bold();
            t.Span(text);
        });

    static void Boxed(ColumnDescriptor col, string text) =>
        col.Item().PaddingVertical(4).Border(0.8f).Padding(8).Text(t => { t.DefaultTextStyle(x => x.LineHeight(1.6f)); Rich(t, text); });

    static void Passage(ColumnDescriptor col, string text) =>
        col.Item().PaddingVertical(4).PaddingHorizontal(4).Text(t => { t.DefaultTextStyle(x => x.LineHeight(1.7f)); Rich(t, text); });

    static void Section(IDocumentContainer d, string head, Action<ColumnDescriptor> body)
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.MarginHorizontal(18, Unit.Millimetre);
            p.MarginVertical(14, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(Min, Ko).FontSize(11).LineHeight(1.45f));
            p.Header().PaddingBottom(6).BorderBottom(0.6f).AlignCenter().Text(head).FontFamily(Goth).FontSize(9);
            p.Content().PaddingTop(6).Column(body);
            p.Footer().AlignCenter().Text(t => { t.Span("– "); t.CurrentPageNumber(); t.Span(" –"); });
        });
    }

    static void Cover(IDocumentContainer d, string no)
    {
        d.Page(p =>
        {
            p.Size(PageSizes.A4);
            p.Margin(20, Unit.Millimetre);
            p.DefaultTextStyle(x => x.FontFamily(Goth, Ko));
            p.Content().Column(c =>
            {
                c.Item().PaddingTop(30).AlignCenter().Text($"日本語能力試験 模擬試験　第{int.Parse(no)}回").FontSize(26).Bold();
                c.Item().PaddingTop(40).AlignCenter().Text("N3").FontSize(110).Bold();
                c.Item().PaddingTop(20).AlignCenter().Text("言語知識（文字・語彙・文法）・読解・聴解").FontSize(17).Bold();
                c.Item().AlignCenter().Text("Language Knowledge (Vocabulary / Grammar)・Reading・Listening").FontSize(10);
                c.Item().PaddingTop(10).AlignCenter().Text("（140分）").FontSize(18).Bold();
                c.Item().PaddingTop(30).Border(1).Padding(14).Column(n =>
                {
                    n.Item().AlignCenter().Text("注　意").FontSize(16);
                    n.Item().AlignCenter().PaddingBottom(8).Text("Notes").FontSize(12);
                    foreach (var line in new[]
                    {
                        "1. 試験が始まるまで、この問題用紙を開けないでください。",
                        "2. この問題用紙を持って帰ることはできません。",
                        "3. 時間：文字・語彙 30分／文法・読解 70分／聴解 40分",
                        "4. 問題には解答番号の 1、2、3 … が付いています。解答は、解答用紙にある同じ番号のところにマークしてください。",
                        "5. この模擬試験は学習用に新しく作成したもので、実際の試験問題ではありません。",
                    }) n.Item().PaddingBottom(4).Text(line).FontFamily(Min, Ko).FontSize(11);
                });
                c.Item().PaddingTop(24).Row(r =>
                {
                    r.RelativeItem().Border(0.8f).Padding(8).Text("受験番号  Examinee Registration Number").FontSize(9);
                });
                c.Item().PaddingTop(6).Row(r =>
                {
                    r.RelativeItem().Border(0.8f).Padding(8).Text("名前  Name").FontSize(9);
                });
            });
        });
    }

    public static void Build(JsonNode s, string no, string path)
    {
        var m = s["moji"]!; var b = s["bunpo"]!; var dk = s["dokkai"]!; var ck = s["chokai"]!;
        string H(string part) => $"N3 模擬試験 第{int.Parse(no)}回・{part}";
        Document.Create(d =>
        {
            Cover(d, no);
            Section(d, H("言語知識（文字・語彙）（30分）"), col =>
            {
                int n = 1;
                Instr(col, "問題１", "＿＿＿のことばの読み方として最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in m["p1"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Instr(col, "問題２", "＿＿＿のことばを漢字で書くとき、最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in m["p2"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Instr(col, "問題３", "（　　）に入れるのに最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in m["p3"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Instr(col, "問題４", "＿＿＿に意味が最も近いものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in m["p4"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Instr(col, "問題５", "つぎのことばの使い方として最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in m["p5"].A())
                {
                    col.Item().Row(r =>
                    {
                        r.ConstantItem(12, Unit.Millimetre).Element(c => Num(c, $"{n++}"));
                        r.RelativeItem().PaddingTop(1).Text(q["w"].S()).FontSize(13).Bold();
                    });
                    Options(col, q["o"].Strs());
                }
            });
            Section(d, H("言語知識（文法）・読解（70分）"), col =>
            {
                int n = 1;
                Instr(col, "問題１", "つぎの文の（　　）に入れるのに最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in b["p1"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Instr(col, "問題２", "つぎの文の　★　に入る最もよいものを、１・２・３・４から一つえらびなさい。");
                foreach (var q in b["p2"].A())
                {
                    int star = q["star"].I();
                    var blanks = string.Join("　", Enumerable.Range(1, 4).Select(i => i == star ? "＿＿★＿＿" : "＿＿＿＿"));
                    Question(col, $"{n++}", $"{q["pre"].S()}　{blanks}　{q["post"].S()}", q["o"].Strs());
                }
                var p3 = b["p3"]!;
                Instr(col, "問題３", $"つぎの文章を読んで、文章全体の内容を考えて、（{n}）から（{n + 3}）の中に入る最もよいものを、１・２・３・４から一つえらびなさい。");
                col.Item().PaddingBottom(4).Text(p3["intro"].S());
                col.Item().Border(0.8f).Padding(10).Column(c =>
                {
                    c.Item().AlignCenter().Text(p3["title"].S()).Bold();
                    c.Item().AlignRight().Text(p3["author"].S());
                    c.Item().PaddingTop(6).Text(t => { t.DefaultTextStyle(x => x.LineHeight(1.8f)); Rich(t, p3["text"].S()); });
                });
                foreach (var q in p3["items"].A()) Question(col, $"{n++}", "", q["o"].Strs());

                col.Item().PageBreak();
                Instr(col, "問題４", "つぎの（１）から（４）の文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
                int k = 1;
                foreach (var t in dk["p4"].A())
                {
                    col.Item().PaddingTop(4).Text($"（{k++}）").FontFamily(Goth);
                    if (t["lead"] != null) col.Item().Text(t["lead"].S());
                    if (t["box"] != null) Boxed(col, t["box"].S());
                    if (t["text"] != null) Passage(col, t["text"].S());
                    Question(col, $"{n++}", t["q"].S(), t["o"].Strs());
                }
                col.Item().PageBreak();
                Instr(col, "問題５", "つぎの（１）と（２）の文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
                k = 1;
                foreach (var t in dk["p5"].A())
                {
                    col.Item().PaddingTop(4).Text($"（{k++}）").FontFamily(Goth);
                    Passage(col, t["text"].S());
                    foreach (var q in t["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                }
                col.Item().PageBreak();
                Instr(col, "問題６", "つぎの文章を読んで、質問に答えなさい。答えは、１・２・３・４から最もよいものを一つえらびなさい。");
                Passage(col, dk["p6"]!["text"].S());
                foreach (var q in dk["p6"]!["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                col.Item().PageBreak();
                var p7 = dk["p7"]!;
                Instr(col, "問題７", p7["lead"].S() + "答えは、１・２・３・４から最もよいものを一つえらびなさい。");
                foreach (var q in p7["qs"].A()) Question(col, $"{n++}", q["q"].S(), q["o"].Strs());
                Boxed(col, p7["info"].S());
            });
            Section(d, H("聴解（40分）"), col =>
            {
                Instr(col, "問題１", "問題１では、まず質問を聞いてください。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。");
                int i = 1;
                foreach (var q in ck["p1"].A()) Question(col, $"{i++}番", "", q["o"].Strs());
                col.Item().PageBreak();
                Instr(col, "問題２", "問題２では、まず質問を聞いてください。そのあと、問題用紙を見てください。読む時間があります。それから話を聞いて、問題用紙の１から４の中から、最もよいものを一つえらんでください。");
                i = 1;
                foreach (var q in ck["p2"].A()) Question(col, $"{i++}番", "", q["o"].Strs());
                col.Item().PageBreak();
                Instr(col, "問題３", "問題３では、問題用紙に何もいんさつされていません。この問題は、全体としてどんな内容かを聞く問題です。話の前に質問はありません。まず話を聞いてください。それから、質問とせんたくしを聞いて、１から４の中から、最もよいものを一つえらんでください。");
                col.Item().Height(60).Border(0.5f).Padding(6).Text("－メモ－").FontSize(9);
                col.Item().PageBreak();
                Instr(col, "問題４", "問題４では、えを見ながら質問を聞いてください。やじるし（➡）の人は何と言いますか。１から３の中から、最もよいものを一つえらんでください。");
                i = 1;
                foreach (var q in ck["p4"].A())
                {
                    var n = i++;
                    col.Item().PaddingTop(6).Row(r =>
                    {
                        r.ConstantItem(16, Unit.Millimetre).Element(c => Num(c, $"{n}番"));
                        r.RelativeItem().Height(48, Unit.Millimetre).Svg(Scene.Svg(q["scene"]));
                    });
                }
                col.Item().PageBreak();
                Instr(col, "問題５", "問題５では、問題用紙に何もいんさつされていません。まず文を聞いてください。それから、そのへんじを聞いて、１から３の中から、最もよいものを一つえらんでください。");
                col.Item().Height(60).Border(0.5f).Padding(6).Text("－メモ－").FontSize(9);
            });
        }).GeneratePdf(path);
    }

    public static void BuildAnswers(JsonNode s, string no, string path)
    {
        var ck = s["chokai"]!;
        Document.Create(d =>
        {
            d.Page(p =>
            {
                p.Size(PageSizes.A4);
                p.Margin(16, Unit.Millimetre);
                p.DefaultTextStyle(x => x.FontFamily(Min, Ko).FontSize(10.5f).LineHeight(1.5f));
                p.Header().PaddingBottom(6).BorderBottom(0.6f).Text($"N3 模擬試験 第{int.Parse(no)}回　解答・聴解スクリプト・単語").FontFamily(Goth).FontSize(10);
                p.Content().Column(col =>
                {
                    void Key(string title, IEnumerable<(string label, int ans)> items)
                    {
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

                    col.Item().PageBreak();
                    col.Item().Text("聴解スクリプト").FontFamily(Goth).FontSize(13).Bold();
                    foreach (var (kind, line) in Audio.Script(s))
                    {
                        if (kind == "pause" || kind == "chime") continue;
                        if (kind == "N" && (line.StartsWith("問題") && line.Length <= 4))
                        { col.Item().PaddingTop(10).Text(line).FontFamily(Goth).Bold(); continue; }
                        var who = kind switch { "M" => "男：", "F" => "女：", "M2" => "男２：", "F2" => "女２：", _ => "" };
                        col.Item().PaddingLeft(kind == "N" ? 0 : 10).Text(who + line).FontSize(10);
                    }

                    col.Item().PageBreak();
                    col.Item().Text("単語リスト（단어장）").FontFamily(Goth).FontSize(13).Bold();
                    col.Item().PaddingTop(6).Table(tb =>
                    {
                        tb.ColumnsDefinition(cd => { cd.RelativeColumn(3); cd.RelativeColumn(4); cd.RelativeColumn(6); });
                        foreach (var h in new[] { "単語", "読み方", "뜻" })
                            tb.Cell().Background(Colors.Grey.Lighten3).Border(0.4f).Padding(3).Text(h).FontFamily(Goth, Ko).Bold();
                        foreach (var v in s["vocab"].A())
                            foreach (var cell in v.Strs())
                                tb.Cell().Border(0.4f).Padding(3).Text(cell);
                    });
                });
                p.Footer().AlignCenter().Text(t => t.CurrentPageNumber());
            });
        }).GeneratePdf(path);
    }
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
        // 원본 녹음 측정값(중앙 피치)에 맞춤: 해설 여성 ~225Hz, 번호 남성 ~140Hz, 대화 남 ~165Hz, 대화 여 ~290Hz
        ["N"] = ("ja-JP-NanamiNeural", "-6%", "-28Hz"),
        ["NM"] = ("ja-JP-KeitaNeural", "-6%", "+20Hz"),
        ["F"] = ("ja-JP-NanamiNeural", "+0%", "+32Hz"),
        ["F2"] = ("ja-JP-NanamiNeural", "+5%", "+52Hz"),
        ["M"] = ("ja-JP-KeitaNeural", "+0%", "+62Hz"),
        ["M2"] = ("ja-JP-KeitaNeural", "-3%", "+42Hz"),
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




