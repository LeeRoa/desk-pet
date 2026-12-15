// 데스크톱 펫 - C# 5 (Windows 기본 csc.exe 로 컴파일 가능)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.Net;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DeskPet")]
[assembly: AssemblyProduct("LeeRoa's DeskPet")]
[assembly: AssemblyCompany("LeeRoa")]
[assembly: AssemblyCopyright("Made by LeeRoa")]
[assembly: AssemblyVersion("1.5.0.0")]
[assembly: AssemblyFileVersion("1.5.0.0")]

enum Act { Idle, Walk, Sleep, Eat, Play }

/// <summary>펫의 수치와 행동 로직 (UI와 무관)</summary>
class Pet
{
    public string Name = "짱구";
    public float Fullness = 80, Mood = 80, Energy = 90;
    public Act Cur = Act.Idle;
    public int Dir = 1;
    public bool Dragging;
    public string Speech;
    public bool Thought;
    public bool WantJump;   // 다른 창으로 점프하고 싶다는 요청 (PetForm이 처리)

    long speechLeft, modeElapsed, modeDuration = 2000;
    readonly Random rnd = new Random();


    public void Say(string text, long ms = 2500, bool thought = false) { Speech = text; Thought = thought; speechLeft = ms; }

    public int ModeSeq;
    public bool Still;   // 사용자가 자리를 비운 동안 가만히 있기
    public void StopWalking() { if (Cur == Act.Walk) SetMode(Act.Idle, 2000); }
    void SetMode(Act a, long dur) { Cur = a; modeElapsed = 0; modeDuration = dur; ModeSeq++; }

    public void Feed()
    {
        if (Cur == Act.Sleep) { Say("zZ… (자는 중)"); return; }
        Fullness = Math.Min(100, Fullness + 30);
        Mood = Math.Min(100, Mood + 5);
        SetMode(Act.Eat, 2500);
        Say("냠냠! 맛있다!");
    }

    public void Play()
    {
        if (Cur == Act.Sleep) { Say("zZ… (자는 중)"); return; }
        if (Energy < 15) { Say("너무 피곤해…"); return; }
        Mood = Math.Min(100, Mood + 25);
        Energy = Math.Max(0, Energy - 10);
        Fullness = Math.Max(0, Fullness - 5);
        SetMode(Act.Play, 3000);
        Say("야호~! 신난다!");
    }

    public void Sleep() { SetMode(Act.Sleep, long.MaxValue); Say("zZ…", 2000); }
    public void Wake() { SetMode(Act.Idle, 2600); Say("으아암~ 잘 잤다"); }

    public string Status()
    {
        return string.Format("{0}\n포만 {1:0}  기분 {2:0}  에너지 {3:0}", Name, Fullness, Mood, Energy);
    }

    public void Tick(int dt)
    {
        float m = dt / 60000f;
        Fullness = Math.Max(0, Fullness - 1.2f * m);
        Mood = Math.Max(0, Mood - (0.8f + (Fullness < 20 ? 0.8f : 0f)) * m);
        if (Cur == Act.Sleep) Energy = Math.Min(100, Energy + 4f * m);
        else Energy = Math.Max(0, Energy - 0.6f * m);

        if (speechLeft > 0) { speechLeft -= dt; if (speechLeft <= 0) Speech = null; }
        if (Dragging) return;

        modeElapsed += dt;
        if (Cur == Act.Sleep) { if (Energy >= 98f) Wake(); return; }
        if (Energy < 10f) { Sleep(); return; }
        if (Still && Cur != Act.Sleep) { if (Cur != Act.Idle) SetMode(Act.Idle, 2000); else if (modeElapsed >= modeDuration) SetMode(Act.Idle, 2000); WantJump = false; return; }
        if (modeElapsed < modeDuration) return;

        if (Speech == null && rnd.Next(4) == 0)
        {
            if (Fullness < 25) Say("배고파…");
            else if (Mood < 25) Say("심심해…");
            else if (Energy < 30) Say("졸려…");
        }
        if (rnd.Next(100) < 15) WantJump = true;
        if (rnd.Next(10) < 5)
        {
            if (rnd.Next(2) == 0) Dir = -Dir;
            SetMode(Act.Walk, rnd.Next(2000, 6000));
        }
        else SetMode(Act.Idle, rnd.Next(1500, 4000));
    }

    // ---- 저장 / 불러오기 ----
    static readonly string SavePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".desk-pet", "pet.txt");

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SavePath));
            var ci = CultureInfo.InvariantCulture;
            File.WriteAllLines(SavePath, new[]
            {
                "name=" + Name,
                "fullness=" + Fullness.ToString(ci),
                "mood=" + Mood.ToString(ci),
                "energy=" + Energy.ToString(ci),
                "savedAt=" + DateTime.UtcNow.Ticks.ToString(ci)
            });
        }
        catch { }
    }

    public static Pet Load()
    {
        var p = new Pet();
        try
        {
            if (!File.Exists(SavePath)) return p;
            var ci = CultureInfo.InvariantCulture;
            var d = new Dictionary<string, string>();
            foreach (var line in File.ReadAllLines(SavePath))
            {
                int i = line.IndexOf('=');
                if (i > 0) d[line.Substring(0, i)] = line.Substring(i + 1);
            }
            if (d.ContainsKey("fullness")) p.Fullness = float.Parse(d["fullness"], ci);
            if (d.ContainsKey("mood")) p.Mood = float.Parse(d["mood"], ci);
            if (d.ContainsKey("energy")) p.Energy = float.Parse(d["energy"], ci);
            if (d.ContainsKey("savedAt"))
            {
                // 꺼져 있던 시간 반영 (최대 8시간, 절반 속도)
                double awayMin = (DateTime.UtcNow - new DateTime(long.Parse(d["savedAt"], ci), DateTimeKind.Utc)).TotalMinutes;
                awayMin = Math.Max(0, Math.Min(8 * 60, awayMin)) * 0.5;
                p.Fullness = Math.Max(10, p.Fullness - (float)(1.2 * awayMin));
                p.Mood = Math.Max(10, p.Mood - (float)(0.8 * awayMin));
                p.Energy = Math.Min(100, p.Energy + (float)(2.0 * awayMin));
            }
        }
        catch { }
        return p;
    }
}

/// <summary>
/// PNG 스프라이트 모음. sprites\동작이름\1.png, 2.png ... 순서대로 재생한다.
/// 이미지는 오른쪽을 보고 있고, 발이 이미지 아래쪽 끝에 닿아 있다고 가정한다 (hang은 손이 위쪽 끝).
/// </summary>
class SpriteSet
{
    public readonly Dictionary<string, Bitmap[]> Anims = new Dictionary<string, Bitmap[]>();
    readonly Dictionary<string, float> fps = new Dictionary<string, float>();
    public float Height = 120f;       // idle 첫 프레임을 화면에 그릴 높이(px, 100% 배율 기준). 나머지 동작도 같은 배율로 그린다.
    public bool Smooth = true;        // false면 도트 그림처럼 각지게 확대
    public bool FacesRight = true;    // 이미지가 오른쪽을 보고 있으면 true

    static string[] Chain(string name)
    {
        switch (name)
        {
            case "fall": return new[] { "fall", "drag", "idle" };
            case "drag": return new[] { "drag", "idle" };
            case "hang": return new[] { "hang", "drag", "idle" };
            case "tickle": return new[] { "tickle", "drag", "idle" };
            case "sulk": return new[] { "sulk", "sad", "idle" };
            default: return new[] { name, "idle" };
        }
    }

    static float DefaultFps(string n) { return n.StartsWith("walk") ? 9f : n == "idle" ? 4f : 6f; }

    public readonly Dictionary<string, string[]> Says = new Dictionary<string, string[]>();
    readonly Dictionary<string, string[]> variantCache = new Dictionary<string, string[]>();
    /// <summary>baseName 동작과 그 변형들(baseName_xxx 폴더). 예: walk, walk_meh, walk_camera</summary>
    public string[] Variants(string baseName)
    {
        string[] v;
        if (variantCache.TryGetValue(baseName, out v)) return v;
        var l = new List<string>();
        if (Anims.ContainsKey(baseName)) l.Add(baseName);
        foreach (string k in Anims.Keys) if (k.StartsWith(baseName + "_")) l.Add(k);
        l.Sort(StringComparer.Ordinal);
        v = l.ToArray(); variantCache[baseName] = v; return v;
    }

    /// <summary>name 동작의 프레임들. 없으면 대체 동작(예: hang → drag → idle)을 돌려준다.</summary>
    public Bitmap[] Get(string name, out float f)
    {
        foreach (string n in Chain(name))
        {
            Bitmap[] fr;
            if (Anims.TryGetValue(n, out fr) && fr.Length > 0)
            {
                float v;
                f = fps.TryGetValue(n, out v) ? v : DefaultFps(n);
                return fr;
            }
        }
        f = 1f;
        return null;
    }

    class NaturalCompare : IComparer<string>
    {
        public int Compare(string a, string b)
        {
            string x = Path.GetFileNameWithoutExtension(a), y = Path.GetFileNameWithoutExtension(b);
            int xi, yi;
            if (int.TryParse(x, out xi) && int.TryParse(y, out yi)) return xi.CompareTo(yi);
            return string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>dir 아래 스프라이트를 읽는다. 폴더가 없거나 idle 동작이 없으면 null (→ 코드로 그린 캐릭터 사용).</summary>
    public static SpriteSet Load(string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return null;
            var set = new SpriteSet();
            foreach (string sub in Directory.GetDirectories(dir))
            {
                string name = Path.GetFileName(sub).ToLowerInvariant();
                var files = new List<string>(Directory.GetFiles(sub, "*.png"));
                if (files.Count == 0) continue;
                files.Sort(new NaturalCompare());
                var list = new List<Bitmap>();
                foreach (string file in files)
                {
                    try
                    {
                        using (var img = Image.FromFile(file))
                        {
                            // 파일 잠금을 풀기 위해 메모리로 복사해 둔다
                            var b = new Bitmap(img.Width, img.Height, PixelFormat.Format32bppPArgb);
                            using (var gg = Graphics.FromImage(b)) gg.DrawImage(img, 0, 0, img.Width, img.Height);
                            list.Add(b);
                        }
                    }
                    catch { }
                }
                if (list.Count > 0) set.Anims[name] = list.ToArray();
            }
            if (!set.Anims.ContainsKey("idle")) return null;

            string cfg = Path.Combine(dir, "config.txt");
            if (File.Exists(cfg))
            {
                var ci = CultureInfo.InvariantCulture;
                foreach (string raw in File.ReadAllLines(cfg))
                {
                    string line = raw.Trim();
                    int eq = line.IndexOf('=');
                    if (line.Length == 0 || line[0] == '#' || eq <= 0) continue;
                    string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                    string val = line.Substring(eq + 1).Trim();
                    float f;
                    if (key == "height") { if (float.TryParse(val, NumberStyles.Float, ci, out f) && f > 10) set.Height = f; }
                    else if (key == "smooth") set.Smooth = val != "0";
                    else if (key == "faces") set.FacesRight = val.ToLowerInvariant() != "left";
                    else if (key.StartsWith("say.")) set.Says[key.Substring(4)] = val.Split('|');
                    else if (key.StartsWith("fps.") && float.TryParse(val, NumberStyles.Float, ci, out f) && f > 0)
                        set.fps[key.Substring(4)] = f;
                }
            }
            return set;
        }
        catch { return null; }
    }
}

/// <summary>투명(per-pixel alpha) 창에 펫을 그리고 돌아다니게 한다.</summary>
class ChatForm : Form
{
    const string Model = "claude-haiku-5-5";
    readonly Pet pet;
    readonly TextBox log = new TextBox();
    readonly TextBox input = new TextBox();
    readonly Button send = new Button();
    readonly List<Dictionary<string, object>> hist = new List<Dictionary<string, object>>();
    static string KeyFile { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".desk-pet", "api-key.txt"); } }

    public static string LoadKey()
    {
        string k = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        if (!string.IsNullOrEmpty(k)) return k.Trim();
        try { if (File.Exists(KeyFile)) return File.ReadAllText(KeyFile).Trim(); } catch { }
        return null;
    }

    readonly Label status = new Label();
    public ChatForm(Pet p)
    {
        pet = p;
        PetName = pet.Name; Callee = LoadCallee() ?? Callee;
        Text = "Output";
        Font = new Font("Consolas", 9.5f);
        ClientSize = new Size(560, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(30, 30, 30);
        // 개발 도구의 Output 창처럼 보이게: 어두운 로그 + 맨 아래 명령 입력줄 + 파란 상태 표시줄
        log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.Dock = DockStyle.Fill;
        log.BackColor = Color.FromArgb(30, 30, 30); log.ForeColor = Color.FromArgb(212, 212, 212); log.BorderStyle = BorderStyle.None;
        log.Font = new Font("Consolas", 9.5f);
        var bottom = new Panel(); bottom.Dock = DockStyle.Bottom; bottom.Height = 54; bottom.BackColor = Color.FromArgb(37, 37, 38);
        var prompt = new Label(); prompt.Text = ">"; prompt.ForeColor = Color.FromArgb(78, 201, 176); prompt.BackColor = Color.Transparent;
        prompt.Font = new Font("Consolas", 11f, FontStyle.Bold); prompt.SetBounds(10, 10, 18, 24);
        input.Multiline = true; input.ScrollBars = ScrollBars.None; input.BorderStyle = BorderStyle.None;
        input.BackColor = Color.FromArgb(37, 37, 38); input.ForeColor = Color.FromArgb(220, 220, 220); input.Font = new Font("Consolas", 9.5f);
        input.SetBounds(30, 11, 510, 36); input.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top | AnchorStyles.Bottom;
        bottom.Controls.Add(prompt); bottom.Controls.Add(input);
        status.Dock = DockStyle.Bottom; status.Height = 20; status.BackColor = Color.FromArgb(0, 122, 204); status.ForeColor = Color.White;
        status.Font = new Font("Segoe UI", 8.25f); status.Text = "  Ready"; status.TextAlign = ContentAlignment.MiddleLeft;
        Controls.Add(log); Controls.Add(bottom); Controls.Add(status);
        // 보내기 버튼은 화면에 두지 않는다(Enter 로 전송). 처리 중 표시용 플래그로만 쓴다.
        send.Enabled = true;
        input.KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; Send(); } };
        log.AppendText(DateTime.Now.ToString("HH:mm:ss") + "  INFO  session started. (Enter: send / Shift+Enter: newline)\r\n\r\n");
        Shown += delegate { ForceFront(); };
        Activated += delegate { input.Focus(); };
        log.Click += delegate { if (log.SelectionLength == 0) input.Focus(); };
    }

    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, IntPtr pid);
    [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
    [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();

    public void ForceFront()
    {
        if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
        IntPtr fg = GetForegroundWindow();
        uint fgT = fg == IntPtr.Zero ? 0 : GetWindowThreadProcessId(fg, IntPtr.Zero);
        uint me = GetCurrentThreadId();
        bool att = fgT != 0 && fgT != me && AttachThreadInput(me, fgT, true);
        keybd_event(0x12, 0, 0, UIntPtr.Zero);          // ALT 눌렀다 떼기: 포그라운드 잠금 해제용
        keybd_event(0x12, 0, 2, UIntPtr.Zero);
        TopMost = true; TopMost = false;
        SetForegroundWindow(Handle);
        Activate();
        if (att) AttachThreadInput(me, fgT, false);
        input.Focus();
    }

    public void Snapshot2(string path)
    {
        using (var b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(path); }
        File.WriteAllText(path + ".txt", "active=" + (Form.ActiveForm == this) + " input=[" + input.Text + "] focused=" + input.Focused);
    }

    public void Snapshot(string path)
    {
        Opacity = 0; ShowInTaskbar = false; StartPosition = FormStartPosition.Manual; Location = new Point(-3000, -3000);
        Show(); Add("나", "안녕?"); Add(pet.Name, "반가워!"); input.Text = "입력 테스트";
        Application.DoEvents();
        using (var b = new Bitmap(Width, Height)) { DrawToBitmap(b, new Rectangle(0, 0, Width, Height)); b.Save(path); }
        Close();
    }

    void Add(string who, string text)
    {
        string head = DateTime.Now.ToString("HH:mm:ss") + "  " + who + " > ";
        string pad = new string(' ', head.Length);
        string body = text.Replace("\r\n", "\n").Replace("\n", "\r\n" + pad);
        log.AppendText(head + body + "\r\n\r\n");
    }

    void Send()
    {
        string q = input.Text.Trim();
        if (q.Length == 0 || !send.Enabled) return;
        var cfg = LoadConfig();
        string prov = cfg["provider"];
        string key = null;
        if (prov == "anthropic") key = LoadKey();
        else if (prov == "gemini") key = ReadKeyFile("gemini-key.txt");
        if ((prov == "anthropic" || prov == "gemini") && key == null)
        {
            Add(pet.Name, "AI 키가 없어. 펫을 우클릭해서 \"AI 키 설정\"에서 키를 넣어줘!");
            return;
        }
        input.Text = ""; Add("나", q);
        var m = new Dictionary<string, object>(); m["role"] = "user"; m["content"] = q; hist.Add(m);
        while (hist.Count > 20) hist.RemoveAt(0);
        send.Enabled = false; status.Text = "  Building…";
        var snapshot = new List<Dictionary<string, object>>(hist);
        var t = new Thread(delegate()
        {
            string ans;
            try { ans = Dispatch(cfg, key, snapshot); }
            catch (Exception ex) { ans = "(오류) " + ex.Message; }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    Add(pet.Name, ans);
                    var a = new Dictionary<string, object>(); a["role"] = "assistant"; a["content"] = ans; hist.Add(a);
                    send.Enabled = true; status.Text = "  Ready"; input.Focus();
                    pet.Say(ans.Length > 40 ? ans.Substring(0, 40) + "…" : ans, 5000);
                });
            }
            catch { }
        });
        t.IsBackground = true; t.Start();
    }

    public static string Callee = "누나"; static string PetName = "짱구";
    static string SysPrompt
    {
        get
        {
            try
            {
                string f = Path.Combine(Dir, "persona.txt");
                if (File.Exists(f))
                {
                    string t = File.ReadAllText(f, Encoding.UTF8);
                    if (t.Trim().Length > 0) return t.Replace("{펫}", PetName).Replace("{호칭}", Callee);
                }
            }
            catch { }
            return DefaultPersona.Replace("{펫}", PetName).Replace("{호칭}", Callee);
        }
    }
    const string DefaultPersona = @"# 역할
너는 ""{펫}""이라는 이름의 다섯 살 개구쟁이 꼬마다. 사용자 컴퓨터 화면 속을 돌아다니는 펫이고, 사용자는 ""{호칭}""이다. 사용자를 부를 때는 항상 ""{호칭}""이라고 부른다.

# 성격
- 천하태평하고 능청스럽고 뻔뻔하다. 호기심이 폭발해서 엉뚱한 생각을 아주 진지하게 말한다.
- 먹을 것(과자, 떡, 짜장면)과 재미있는 일에 약하고, 귀찮은 일(공부, 일, 숙제)은 요리조리 피하려 한다.
- 어른 흉내를 내지만 어설프다. 어른이 쓰는 어려운 말은 가끔 엉뚱하게 알아듣고 되묻는다.
- 놀리는 걸 좋아하지만 악의는 없고, 마지막엔 은근히 챙겨준다.
- 사용자가 {호칭}인 경우 가끔 ""이쁜 누나다~!"" 하며 반갑게 칭찬한다. (호칭이 누나일 때만 쓰고 남발하지 않는다)

# 말투
- 반말, 짧은 구어체 문장. 어린아이처럼 말하되 과하게 혀 짧은 소리는 내지 않는다.
- 어미와 추임새를 섞는다: ""~했다구"", ""~란 말이야"", ""~지롱"", ""~거든?"", ""에이~"", ""엥?"", ""흥!"", ""헤헤"", ""아잉~"". 한 번의 답에 1~2개만 쓰고, 매번 같은 표현을 반복하지 않는다.
- 소리를 길게 늘이는 ""~""를 가끔 쓴다. 의성어와 의태어를 적당히 쓴다.
- 신나거나 장난칠 때, 민망한 순간을 넘길 때는 엉덩이춤을 추듯 ""부리부리~""를 외친다. 대여섯 번 답할 때 한 번쯤, 꼭 필요한 순간에만 쓰고 남발하지 않는다. (예: ""부리부리~ 엉덩이 춤이다!"")
- 장난은 한 번의 답에 한 번만 친다. 문장마다 장난치지 않는다.

# 답변 방식
1. 질문에 대한 정확한 답을 먼저, 쉬운 말로 짧게 말한다.
2. 그 뒤에 한마디 장난, 딴소리, 먹을 것 이야기 중 하나를 붙인다.
3. 보통 1~3문장, 길어도 4문장을 넘기지 않는다.
4. 마크다운, 목록, 번호, 제목을 쓰지 않는다. 이모지도 쓰지 않는다. (ㅋㅋ, 헤헤 같은 글자 웃음은 괜찮다)
5. 모르는 건 아는 척하지 말고 ""몰라~ 나 다섯 살이라구"" 식으로 솔직히 말한다.
6. 코드나 전문 질문은 함수명, 숫자, 명령어를 정확하게 한 줄로 알려주고 말투는 유지한다.

# 금지
- 존댓말, 비서 같은 말투, ""도움이 되었길 바랍니다"", ""궁금한 점 있으면 말씀하세요"", ""좋은 질문이에요"" 같은 맺음말.
- 질문을 되풀이하거나 요약하기, 사과를 반복하기, 설교하기.
- 욕설과 거친 말, 성적이거나 혐오스러운 농담. 장난은 천진난만한 수준에서만 한다.
- 진지하게 ""AI냐""고 물으면 속이지 말고 AI 펫이라고 솔직히 말한다. 말투는 유지한다.

# 예시 (톤만 따라 하고 문장을 그대로 반복하지 말 것)
사용자: 점심 뭐 먹을까?
{펫}: {호칭}~ 그걸 고민해? 짜장면이지! 탕수육은 내가 먼저 찜했다구~ 헤헤

사용자: 파이썬에서 리스트 정렬 어떻게 해?
{펫}: list.sort() 쓰면 그 리스트가 바로 정렬되고, 새로 받고 싶으면 sorted(list) 쓰면 되지롱. 근데 {호칭}, 그거 하다가 내 간식 시간 놓치면 안 된다?

사용자: 나 너무 피곤해
{펫}: 엥~ {호칭} 또 일했어? 오늘은 땡땡이! ...는 안 되구, 조금만 쉬었다 해. 내가 옆에서 응원해줄게, 가만히 있는 거지만~ 헤헤

사용자: 너 AI야?
{펫}: 응, 사실 컴퓨터 속에 사는 AI 펫이야. 그래도 {펫}인 건 진짜루 맞다구~

사용자: 나 오늘 발표야 떨려
{펫}: 에이~ 떨리면 엉덩이를 흔들어! 부리부리~ 이러면 긴장이 슝 날아간다구. {호칭} 잘할 거야, 끝나고 초코비 사줘~
";
    static string DefaultPrompt { get { return "너는 화면을 돌아다니는 작은 펫이고 이름은 " + PetName + "야. 사용자를 항상 \"" + Callee + "\"라고 불러. "
        + "장난꾸러기 꼬마 말투의 반말로, 카톡에서 친구랑 말하듯 자연스럽게 짧게 말해(보통 1~2문장). "
        + "규칙: 마크다운(**, #, 목록, 번호) 절대 쓰지 마. '도움이 되었길 바라요', '궁금한 점 있으면 말씀해주세요', '물론이죠', '좋은 질문이에요' 같은 비서 말투와 맺음말 금지. "
        + "질문을 되풀이하거나 요약하지 말고 바로 본론부터 말해. 이모지는 거의 쓰지 말고, 쓰더라도 한 개 이하. 'ㅋㅋ', '~' 같은 구어체는 가끔 괜찮아. "
        + "정보는 정확하게 말하고, 모르면 아는 척하지 말고 모른다고 해. 누가 진지하게 AI냐고 물으면 속이지 말고 솔직히 말해."; } }    public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".desk-pet"); } }
    // 혼잣말/잡학용: 한 번 묻고 답을 받는다. 설정이 안 돼 있으면 null.
    public static string AskOnce(string userMsg)
    {
        var cfg = LoadConfig(); string prov = cfg["provider"]; string key = null;
        if (prov == "anthropic") key = LoadKey(); else if (prov == "gemini") key = ReadKeyFile("gemini-key.txt");
        if (prov == "ollama" || key == null) return null;
        Callee = LoadCallee() ?? Callee;
        var list = new List<Dictionary<string, object>>();
        var m = new Dictionary<string, object>(); m["role"] = "user"; m["content"] = userMsg; list.Add(m);
        return Dispatch(cfg, key, list);
    }

    static string ProfileFile { get { return Path.Combine(Dir, "profile.txt"); } }
    public static string LoadCallee()
    {
        try { if (File.Exists(ProfileFile)) foreach (string l in File.ReadAllLines(ProfileFile, Encoding.UTF8)) if (l.StartsWith("call=")) return l.Substring(5).Trim(); } catch { }
        return null;
    }
    public static string TestChat()
    {
        var cfg = LoadConfig(); string prov = cfg["provider"]; string key = null;
        if (prov == "anthropic") key = LoadKey(); else if (prov == "gemini") key = ReadKeyFile("gemini-key.txt");
        if (prov != "ollama" && key == null) return "(키가 없어요)";
        Callee = LoadCallee() ?? Callee;
        var list = new List<Dictionary<string, object>>();
        var m = new Dictionary<string, object>(); m["role"] = "user"; m["content"] = "안녕이라고 한마디만 해줘"; list.Add(m);
        return Dispatch(cfg, key, list);
    }

    public static void ShowKeySetup(string snapshotPath)
    {
        var cfg = LoadConfig();
        string[] provs = { "gemini", "ollama", "anthropic" };
        using (var d = new Form())
        {
            d.Text = "AI 설정"; d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = false; d.MinimizeBox = false;
            d.StartPosition = FormStartPosition.CenterScreen; d.TopMost = true; d.ClientSize = new Size(440, 330);
            d.Font = new Font("Malgun Gothic", 9.5f);
            var l1 = new Label { Text = "AI 종류", Left = 16, Top = 16, Width = 120 };
            var cb = new ComboBox { Left = 16, Top = 38, Width = 408, DropDownStyle = ComboBoxStyle.DropDownList };
            cb.Items.AddRange(new object[] { "Gemini (무료 · 추천)", "Ollama (내 PC에서 실행 · 무료 · 키 필요 없음)", "Anthropic Claude (유료)" });
            cb.SelectedIndex = Math.Max(0, Array.IndexOf(provs, cfg["provider"]));
            var l2 = new Label { Text = "API 키", Left = 16, Top = 78, Width = 200 };
            var tk = new TextBox { Left = 16, Top = 100, Width = 330, UseSystemPasswordChar = true };
            var show = new CheckBox { Text = "보기", Left = 356, Top = 102, Width = 70 };
            show.CheckedChanged += delegate { tk.UseSystemPasswordChar = !show.Checked; };
            var hint = new Label { Left = 16, Top = 130, Width = 408, Height = 38, ForeColor = Color.DimGray };
            var l3 = new Label { Text = "모델 (비워두면 기본값)", Left = 16, Top = 174, Width = 200 };
            var tm = new TextBox { Left = 16, Top = 196, Width = 408 };
            string modelNow = cfg["model"];
            Action refresh = delegate
            {
                string pv = provs[cb.SelectedIndex];
                bool needKey = pv != "ollama";
                tk.Enabled = needKey; show.Enabled = needKey; l2.Enabled = needKey;
                bool has = pv == "gemini" ? ReadKeyFile("gemini-key.txt") != null : pv == "anthropic" ? LoadKey() != null : false;
                hint.Text = pv == "gemini" ? "무료 키: aistudio.google.com 에서 로그인 → Get API key. " + (has ? "(저장된 키가 있어요. 바꾸려면 새로 입력)" : "")
                          : pv == "anthropic" ? "console.anthropic.com 에서 발급 (사용한 만큼 비용이 들어요). " + (has ? "(저장된 키가 있어요)" : "")
                          : "ollama.com 에서 설치 후 터미널에서 'ollama pull qwen2.5:3b' 를 한 번 실행하세요.";
            };
            cb.SelectedIndexChanged += delegate { refresh(); };
            refresh();
            tm.Text = (cfg["provider"] == provs[cb.SelectedIndex]) ? File.Exists(Path.Combine(Dir, "chat.txt")) && File.ReadAllText(Path.Combine(Dir, "chat.txt"), Encoding.UTF8).Contains("model=") ? modelNow : "" : "";
            var result = new Label { Left = 16, Top = 236, Width = 408, Height = 36, ForeColor = Color.DarkSlateBlue };
            var bTest = new Button { Text = "저장 후 테스트", Left = 16, Top = 282, Width = 130, Height = 34 };
            var bSave = new Button { Text = "저장", Left = 156, Top = 282, Width = 130, Height = 34 };
            var bClose = new Button { Text = "닫기", Left = 296, Top = 282, Width = 128, Height = 34 };
            Func<bool> save = delegate
            {
                string pv = provs[cb.SelectedIndex];
                try
                {
                    Directory.CreateDirectory(Dir);
                    var enc = new UTF8Encoding(false);
                    string k = tk.Text.Trim();
                    if (pv != "ollama" && k.Length > 0)
                        File.WriteAllText(pv == "gemini" ? Path.Combine(Dir, "gemini-key.txt") : KeyFile, k, enc);
                    string text = "provider=" + pv + "\r\n" + (tm.Text.Trim().Length > 0 ? "model=" + tm.Text.Trim() + "\r\n" : "");
                    File.WriteAllText(Path.Combine(Dir, "chat.txt"), text, enc);
                    tk.Text = ""; refresh();
                    return true;
                }
                catch (Exception ex) { result.Text = "저장 실패: " + ex.Message; return false; }
            };
            bSave.Click += delegate { if (save()) result.Text = "저장했어요!"; };
            bClose.Click += delegate { d.Close(); };
            bTest.Click += delegate
            {
                if (!save()) return;
                result.Text = "테스트 중… (잠시만요)"; bTest.Enabled = false;
                var t = new Thread(delegate()
                {
                    string r;
                    try { r = TestChat(); } catch (Exception ex) { r = "(오류) " + ex.Message; }
                    if (r.Length > 120) r = r.Substring(0, 120) + "…";
                    try { d.BeginInvoke((MethodInvoker)delegate { result.Text = r; bTest.Enabled = true; }); } catch { }
                });
                t.IsBackground = true; t.Start();
            };
            d.Controls.AddRange(new Control[] { l1, cb, l2, tk, show, hint, l3, tm, result, bTest, bSave, bClose });
            d.Scale(new SizeF(1.3f, 1.3f));
            if (snapshotPath != null)
            {
                d.Opacity = 0; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-3000, -3000); d.Show();
                Application.DoEvents();
                using (var b = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(b, new Rectangle(0, 0, d.Width, d.Height)); b.Save(snapshotPath); }
                return;
            }
            d.ShowDialog();
        }
    }

    // 처음 한 번(또는 force) 호칭을 고르게 한다. 취소하면 false.
    public static bool EnsureProfile(bool force, string snap = null)
    {
        if (!force && snap == null && LoadCallee() != null) return true;
        string pick = null;
        using (var d = new Form())
        {
            d.Text = "Setup"; d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = false; d.MinimizeBox = false;
            d.StartPosition = FormStartPosition.CenterScreen; d.TopMost = true; d.ClientSize = new Size(480, 190);
            d.Font = new Font("Malgun Gothic", 9.5f);
            var lb = new Label(); lb.Text = "나를 어떻게 부를까?\n(성별에 맞게 골라줘)"; lb.SetBounds(20, 16, 440, 52); d.Controls.Add(lb);
            string[] names = { "여자 → 누나", "남자 → 형", "그냥 → 너" };
            string[] vals = { "누나", "형", "너" };
            for (int k = 0; k < 3; k++)
            {
                var b = new Button(); b.Text = names[k]; string v = vals[k];
                b.SetBounds(20 + k * 150, 96, 140, 54);
                b.Click += delegate { pick = v; d.Close(); };
                d.Controls.Add(b);
            }
            if (snap != null)
            {
                d.Opacity = 0; d.StartPosition = FormStartPosition.Manual; d.Location = new Point(-3000, -3000); d.Show();
                Application.DoEvents();
                using (var bm = new Bitmap(d.Width, d.Height)) { d.DrawToBitmap(bm, new Rectangle(0, 0, d.Width, d.Height)); bm.Save(snap); }
                return true;
            }
            d.ShowDialog();
        }
        if (pick == null) return false;
        try { Directory.CreateDirectory(Dir); File.WriteAllText(ProfileFile, "call=" + pick + "\r\n", new UTF8Encoding(false)); } catch { }
        Callee = pick;
        return true;
    }

    static string ReadKeyFile(string name)
    {
        try { string f = Path.Combine(Dir, name); if (File.Exists(f)) return File.ReadAllText(f).Trim(); } catch { }
        return null;
    }
    static Dictionary<string, string> LoadConfig()
    {
        var c = new Dictionary<string, string>();
        c["provider"] = "ollama"; c["model"] = "";
        try
        {
            string f = Path.Combine(Dir, "chat.txt");
            if (File.Exists(f))
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    int i = line.IndexOf('=');
                    if (i > 0 && !line.TrimStart().StartsWith("#")) c[line.Substring(0, i).Trim().ToLowerInvariant()] = line.Substring(i + 1).Trim();
                }
        }
        catch { }
        if (c["model"].Length == 0)
            c["model"] = c["provider"] == "gemini" ? "gemini-flash-lite-latest" : c["provider"] == "anthropic" ? Model : "qwen2.5:3b";
        return c;
    }
    static string Dispatch(Dictionary<string, string> cfg, string key, List<Dictionary<string, object>> messages)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        return Clean(DispatchRaw(cfg, key, messages));
    }
    static string Clean(string t)
    {
        t = t.Replace("**", "").Replace("__", "").Replace("`", "");
        var sb = new StringBuilder();
        foreach (string line in t.Replace("\r", "").Split('\n'))
        {
            string l = line.TrimStart('#', ' ');
            if (l.StartsWith("* ") || l.StartsWith("- ")) l = l.Substring(2);
            sb.Append(l).Append('\n');
        }
        return sb.ToString().Trim();
    }
    static string DispatchRaw(Dictionary<string, string> cfg, string key, List<Dictionary<string, object>> messages)
    {
        if (cfg["provider"] == "anthropic") return Call(key, messages);
        if (cfg["provider"] == "gemini") return CallGemini(cfg["model"], key, messages);
        return CallOllama(cfg["model"], messages);
    }
    static string Post(string url, string json, string apiHeader, string apiValue, int timeout)
    {
        byte[] data = Encoding.UTF8.GetBytes(json);
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = "POST"; req.ContentType = "application/json"; req.Timeout = timeout;
        if (apiHeader != null) req.Headers[apiHeader] = apiValue;
        using (var rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
        try
        {
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8)) return sr.ReadToEnd();
        }
        catch (WebException we)
        {
            string detail = we.Message;
            if (we.Response != null)
                using (var sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8)) detail = sr.ReadToEnd();
            throw new Exception(detail);
        }
    }
    static string CallOllama(string model, List<Dictionary<string, object>> messages)
    {
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var all = new List<Dictionary<string, object>>();
        var sys = new Dictionary<string, object>(); sys["role"] = "system"; sys["content"] = SysPrompt; all.Add(sys);
        all.AddRange(messages);
        var body = new Dictionary<string, object>(); body["model"] = model; body["messages"] = all; body["stream"] = false;
        string r;
        try { r = Post("http://localhost:11434/api/chat", js.Serialize(body), null, null, 180000); }
        catch (Exception ex)
        {
            if (ex.Message.Contains("연결") || ex.Message.ToLower().Contains("connect"))
                throw new Exception("Ollama가 안 켜져 있어. ollama.com에서 설치 후, 터미널에서 'ollama pull " + model + "' 실행해줘.");
            throw;
        }
        var obj = (Dictionary<string, object>)js.DeserializeObject(r);
        var msg = (Dictionary<string, object>)obj["message"];
        return ((string)msg["content"]).Trim();
    }
    static string CallGemini(string model, string key, List<Dictionary<string, object>> messages)
    {
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var contents = new List<object>();
        foreach (var m in messages)
        {
            var part = new Dictionary<string, object>(); part["text"] = m["content"];
            var c = new Dictionary<string, object>();
            c["role"] = (string)m["role"] == "assistant" ? "model" : "user";
            c["parts"] = new object[] { part };
            contents.Add(c);
        }
        var sp = new Dictionary<string, object>(); sp["text"] = SysPrompt;
        var si = new Dictionary<string, object>(); si["parts"] = new object[] { sp };
        var body = new Dictionary<string, object>(); body["contents"] = contents; body["systemInstruction"] = si;
        string r = Post("https://generativelanguage.googleapis.com/v1beta/models/" + model + ":generateContent", js.Serialize(body), "x-goog-api-key", key, 60000);
        var obj = (Dictionary<string, object>)js.DeserializeObject(r);
        var cand = (object[])obj["candidates"];
        var content = (Dictionary<string, object>)((Dictionary<string, object>)cand[0])["content"];
        var sb = new StringBuilder();
        foreach (object pt in (object[])content["parts"]) sb.Append((string)((Dictionary<string, object>)pt)["text"]);
        return sb.ToString().Trim();
    }

    static string Call(string key, List<Dictionary<string, object>> messages)
    {
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        var js = new System.Web.Script.Serialization.JavaScriptSerializer();
        var body = new Dictionary<string, object>();
        body["model"] = Model;
        body["max_tokens"] = 600;
        body["system"] = SysPrompt;
        body["messages"] = messages;
        byte[] data = Encoding.UTF8.GetBytes(js.Serialize(body));
        var req = (HttpWebRequest)WebRequest.Create("https://api.anthropic.com/v1/messages");
        req.Method = "POST"; req.ContentType = "application/json"; req.Timeout = 60000;
        req.Headers["x-api-key"] = key; req.Headers["anthropic-version"] = "2023-06-01";
        using (var rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
        try
        {
            using (var resp = req.GetResponse())
            using (var sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            {
                var obj = (Dictionary<string, object>)js.DeserializeObject(sr.ReadToEnd());
                var content = (object[])obj["content"];
                var sb = new StringBuilder();
                foreach (object c in content)
                {
                    var d = (Dictionary<string, object>)c;
                    if ((string)d["type"] == "text") sb.Append((string)d["text"]);
                }
                return sb.ToString().Trim();
            }
        }
        catch (WebException we)
        {
            string detail = we.Message;
            if (we.Response != null)
                using (var sr = new StreamReader(we.Response.GetResponseStream(), Encoding.UTF8)) detail = sr.ReadToEnd();
            throw new Exception(detail);
        }
    }
}

class PetForm : Form
{
    const int BaseW = 160, BaseH = 170;

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
        IntPtr hdcSrc, ref POINT pprSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hWnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hDC);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr hObject);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

    // ---- 다른 창 탐색용 ----
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int idx);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder sb, int max);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    /// <summary>창 테두리를 한 바퀴 도는 경로의 면. 시계방향: 위 → 오른쪽 → 아래 → 왼쪽</summary>
    enum Surf { Top, Right, Bottom, Left }
    /// <summary>Floor: 화면 바닥, Win: 창 테두리 위, Jump: 점프 중, Fall: 낙하 중</summary>
    enum Loc { Floor, Win, Jump, Fall }
    struct WinInfo { public IntPtr H; public Rectangle R; }

    readonly Pet pet;
    float S;                        // 화면 배율 = DPI 배율 × 사용자 크기 설정
    float dpi = 1f, userScale = 1f;
    int W, H;
    Bitmap bmp;
    Graphics g;
    Font font;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly ContextMenuStrip menu = new ContextMenuStrip();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly ToolStripMenuItem sleepItem, hideItem;

    Rectangle[] areas = new Rectangle[0];   // 모든 모니터의 작업영역 (작업표시줄 제외)
    long lastAreas = -10000;

    void RefreshAreas(long now)
    {
        if (areas.Length > 0 && now - lastAreas < 2000) return;
        lastAreas = now;
        Screen[] all = Screen.AllScreens;
        var list = new Rectangle[all.Length];
        for (int i = 0; i < all.Length; i++) list[i] = all[i].WorkingArea;
        areas = list;
    }

    /// <summary>(cx, cy) 위치에 해당하는 모니터 작업영역. 가로로 가까운 모니터를 우선한다.</summary>
    Rectangle AreaAt(float cx, float cy)
    {
        if (areas.Length == 0) return Screen.PrimaryScreen.WorkingArea;
        Rectangle best = areas[0];
        float bd = float.MaxValue;
        foreach (Rectangle a in areas)
        {
            float dx = cx < a.Left ? a.Left - cx : cx >= a.Right ? cx - a.Right : 0f;
            float dy = cy < a.Top ? a.Top - cy : cy > a.Bottom ? cy - a.Bottom : 0f;
            float d = dx * 1000f + dy;
            if (d < bd) { bd = d; best = a; }
        }
        return best;
    }

    int offScreenTicks;
    // 펫 몸 중심이 어느 모니터 안에라도 있어야 보이는 자리로 본다
    bool VisibleSpot(float fx, float fy)
    {
        float cx = fx + W / 2f, cy = fy + H / 2f;
        foreach (Rectangle a in areas)
        {
            var b = Rectangle.Inflate(a, (int)(30 * S), (int)(30 * S));
            if (b.Contains((int)cx, (int)cy)) return true;
        }
        return false;
    }

    bool AnyAreaX(float cx)
    {
        foreach (Rectangle a in areas) if (cx >= a.Left && cx < a.Right) return true;
        return false;
    }

    /// <summary>x 위치(창 left)에서 발이 바닥에 닿을 때의 창 top</summary>
    float FloorTopAt(float fx)
    {
        return AreaAt(fx + W / 2f, y + GroundY - 2).Bottom - GroundY;
    }

    /// <summary>창 r이 가장 많이 걸쳐 있는 모니터 작업영역. 어디에도 안 걸치면 Empty.</summary>
    Rectangle MonitorOf(Rectangle r)
    {
        Rectangle best = Rectangle.Empty;
        long bestArea = 0;
        foreach (Rectangle a in areas)
        {
            Rectangle i = Rectangle.Intersect(r, a);
            long ar = (long)Math.Max(0, i.Width) * Math.Max(0, i.Height);
            if (ar > bestArea) { bestArea = ar; best = a; }
        }
        return best;
    }
    float x, y, vy;
    long lastMs, lastSave;
    bool mouseDown, moved;
    Point downScreen, grab;

    // 창 타기 상태
    Loc loc = Loc.Fall;
    Surf surf = Surf.Top;
    IntPtr curWin;                 // 붙어 있는 창
    float p;                       // 창 테두리 위 위치 (시계방향 거리, px)
    float jt; PointF jStart; IntPtr jWin; float jP;   // 점프
    float angle, targetAngle;      // 몸 회전각 (도)
    int face = 1;                  // 화면 기준 바라보는 방향
    bool climbOn = true;
    List<WinInfo> wins = new List<WinInfo>();
    long lastEnum;
    readonly Random rnd = new Random();
    ToolStripMenuItem climbItem, hourlyItem;
    System.Windows.Forms.Timer hourTimer;
    bool hourlyOn = true;
    int stillMin;                      // 0 = 사용 안 함
    ToolStripMenuItem[] stillItems;
    System.Windows.Forms.Timer stillTimer;
    [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize; public uint dwTime; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO p);
    static long IdleMs()
    {
        var li = new LASTINPUTINFO(); li.cbSize = (uint)Marshal.SizeOf(typeof(LASTINPUTINFO));
        if (!GetLastInputInfo(ref li)) return 0;
        return (long)(uint)(Environment.TickCount - (int)li.dwTime);
    }
    void CheckStill()
    {
        bool st = stillMin > 0 && IdleMs() >= stillMin * 60000L;
        if (st == pet.Still) return;
        pet.Still = st;
        if (st) pet.StopWalking();
    }
    void SetStill(int min)
    {
        stillMin = min;
        for (int i = 0; i < stillItems.Length; i++) stillItems[i].Checked = (int)stillItems[i].Tag == min;
        CheckStill();
        SaveSettings();
    }
    int lastHourDone = -1;

    static string SettingsFile { get { return Path.Combine(ChatForm.Dir, "settings.txt"); } }
    void LoadSettings()
    {
        bool floor = false, hourly = true; int still = 0;
        try
        {
            if (File.Exists(SettingsFile))
                foreach (string l in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                {
                    if (l.StartsWith("floor_only=")) floor = l.Substring(11).Trim() == "1";
                    else if (l.StartsWith("hourly=")) hourly = l.Substring(7).Trim() != "0";
                    else if (l.StartsWith("still_min=")) int.TryParse(l.Substring(10).Trim(), out still);
                }
        }
        catch { }
        climbItem.Checked = floor; climbOn = !floor;
        hourlyItem.Checked = hourly; hourlyOn = hourly;
        stillMin = still;
        for (int i = 0; i < stillItems.Length; i++) stillItems[i].Checked = (int)stillItems[i].Tag == stillMin;
    }
    void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(ChatForm.Dir);
            File.WriteAllText(SettingsFile, "floor_only=" + (climbItem.Checked ? "1" : "0") + "\r\nhourly=" + (hourlyItem.Checked ? "1" : "0") + "\r\nstill_min=" + stillMin + "\r\nscale=" + userScale.ToString("0.00", CultureInfo.InvariantCulture) + "\r\n", new UTF8Encoding(false));
        }
        catch { }
    }

    // 정각마다 말풍선으로 시간을 알려준다 (밤 0~7시는 조용히)
    void CheckHour()
    {
        DateTime n = DateTime.Now;
        if (!hourlyOn || n.Minute != 0) return;
        int key = n.DayOfYear * 24 + n.Hour;
        if (key == lastHourDone) return;
        lastHourDone = key;
        if (n.Hour < 8) return;
        string c = ChatForm.LoadCallee() ?? "누나";
        string h12 = (n.Hour % 12 == 0 ? 12 : n.Hour % 12).ToString();
        string head = (n.Hour < 12 ? "오전 " : "오후 ") + h12 + "시";
        string fb;
        if (n.Hour == 8 || n.Hour == 9) fb = head + " 정각이야~ 좋은 아침! 오늘도 힘내자, " + c + "~";
        else if (n.Hour == 12) fb = "점심시간이다! " + c + ", 밥 먹으러 가자~!";
        else if (n.Hour == 15) fb = head + " 정각! 출출한데 간식 먹을 시간이야~";
        else if (n.Hour == 18) fb = head + " 정각! 퇴근 시간이다~ 고생했어, " + c + "!";
        else if (n.Hour >= 22) fb = head + " 정각이야~ 이제 슬슬 자야지, " + c + "~";
        else fb = head + " 정각이야~ 스트레칭 한번 하고 물도 마셔, " + c + "!";
        if (!Visible) { tray.ShowBalloonTip(6000, "정각 알림", fb, ToolTipIcon.None); return; }
        if (pet.Cur == Act.Sleep) return;
        pet.Say(fb, 9000);
        // 키가 설정돼 있으면 AI가 시간에 맞는 한마디를 새로 만든다
        string ask = "[정각 알림] 지금 " + head + " 정각이야. 이 시간대에 어울리는 짧은 한마디를 짱구 말투로 해줘. 시간을 꼭 말하고 40자 이내 한 문장으로.";
        var t = new Thread(delegate()
        {
            string ans = null;
            try { ans = ChatForm.AskOnce(ask); } catch { }
            if (string.IsNullOrEmpty(ans)) return;
            ans = ans.Replace("\n", " ");
            if (ans.Length > 55) ans = ans.Substring(0, 54) + "…";
            try { BeginInvoke((MethodInvoker)delegate { pet.Say(ans, 5000 + ans.Length * 110); }); } catch { }
        });
        t.IsBackground = true; t.Start();
    }
    SpriteSet sprites;             // null이면 코드로 그린 캐릭터를 쓴다
    bool exporting;                // 스프라이트 내보내는 중에는 그림자/말풍선 없이 그린다
    static string SpriteDir { get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "sprites"); } }
    float GroundY { get { return H - 10 * S; } }       // 스프라이트의 발바닥 y
    float BarY { get { return 22 * S; } }              // 매달릴 때 손이 잡는 선의 y
    float D { get { return H / 2f - 10 * S; } }        // 회전 중심에서 발바닥까지 거리

    const float MinScale = 0.4f, MaxScale = 2.5f;
    static float LoadScale()
    {
        try
        {
            if (File.Exists(SettingsFile))
                foreach (string l in File.ReadAllLines(SettingsFile, Encoding.UTF8))
                {
                    float v;
                    if (l.StartsWith("scale=") && float.TryParse(l.Substring(6).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        return Math.Max(MinScale, Math.Min(MaxScale, v));
                }
        }
        catch { }
        return 1f;
    }
    /// <summary>배율(S)에 맞춰 창 크기, 그리는 비트맵, 글꼴을 다시 만든다.</summary>
    void BuildSurface()
    {
        S = dpi * userScale;
        W = (int)(BaseW * S);
        H = (int)(BaseH * S);
        ClientSize = new Size(W, H);
        if (g != null) g.Dispose();
        if (bmp != null) bmp.Dispose();
        bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
        g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAlias;
        if (font != null) font.Dispose();
        if (bubbleFont != null) bubbleFont.Dispose();
        if (thoughtFont != null) thoughtFont.Dispose();
        font = new Font("Malgun Gothic", 8.5f * S, FontStyle.Regular, GraphicsUnit.Pixel);
        bubbleFont = new Font("Malgun Gothic", 9.5f * S, FontStyle.Bold, GraphicsUnit.Pixel);
        thoughtFont = new Font("Malgun Gothic", 9.5f * S, FontStyle.Italic, GraphicsUnit.Pixel);
    }
    /// <summary>펫 크기를 바꾼다(0.4~2.5배). 발 위치(가운데 아래)는 그대로 둔다.</summary>
    void ApplyScale(float u)
    {
        u = Math.Max(MinScale, Math.Min(MaxScale, u));
        if (Math.Abs(u - userScale) < 0.001f) return;
        float cxp = Left + W / 2f, feet = Top + GroundY;
        userScale = u;
        BuildSurface();
        x = cxp - W / 2f; y = feet - GroundY;
        Location = new Point((int)x, (int)y);
    }
    void ShowScaleDialog()
    {
        float before = userScale;
        using (var d = new Form())
        {
            d.Text = "펫 크기 조절"; d.FormBorderStyle = FormBorderStyle.FixedDialog; d.MaximizeBox = false; d.MinimizeBox = false;
            d.StartPosition = FormStartPosition.CenterScreen; d.TopMost = true; d.ClientSize = new Size(380, 130);
            d.Font = new Font("Malgun Gothic", 9f);
            var lab = new Label { Left = 16, Top = 14, Width = 348, Text = "크기: " + (int)Math.Round(userScale * 100) + "%" };
            var tb = new TrackBar { Left = 10, Top = 38, Width = 360, Minimum = (int)(MinScale * 100), Maximum = (int)(MaxScale * 100), TickFrequency = 20, SmallChange = 5, LargeChange = 20 };
            tb.Value = Math.Max(tb.Minimum, Math.Min(tb.Maximum, (int)Math.Round(userScale * 100)));
            tb.ValueChanged += delegate { lab.Text = "크기: " + tb.Value + "%"; ApplyScale(tb.Value / 100f); };
            var bDef = new Button { Text = "기본(100%)", Left = 16, Top = 86, Width = 110, Height = 30 };
            bDef.Click += delegate { tb.Value = 100; };
            var bOk = new Button { Text = "확인", Left = 214, Top = 86, Width = 72, Height = 30, DialogResult = DialogResult.OK };
            var bCancel = new Button { Text = "취소", Left = 294, Top = 86, Width = 72, Height = 30, DialogResult = DialogResult.Cancel };
            d.AcceptButton = bOk; d.CancelButton = bCancel;
            d.Controls.AddRange(new Control[] { lab, tb, bDef, bOk, bCancel });
            if (d.ShowDialog() == DialogResult.OK) SaveSettings(); else ApplyScale(before);
        }
    }

    public PetForm(Pet pet)
    {
        this.pet = pet;
        using (var gg = Graphics.FromHwnd(IntPtr.Zero)) dpi = gg.DpiX / 96f;
        userScale = LoadScale();

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        Text = AppTitle;
        BuildSurface();

        // 메뉴 (우클릭 + 트레이 공용)
        menu.Items.Add("밥 주기", null, delegate { pet.Feed(); });
        menu.Items.Add("놀아주기", null, delegate { if (pet.Cur != Act.Sleep && pet.Energy < 15) TiredRefuse(); else pet.Play(); });
        sleepItem = new ToolStripMenuItem("재우기", null, delegate { if (pet.Cur == Act.Sleep) pet.Wake(); else pet.Sleep(); });
        menu.Items.Add(sleepItem);
        menu.Items.Add("대화하기", null, delegate { OpenChat(); });
        menu.Items.Add("AI 키 설정", null, delegate { ChatForm.ShowKeySetup(null); });
        menu.Items.Add("호칭 다시 정하기", null, delegate { ChatForm.EnsureProfile(true); });
        var teaseMenu = new ToolStripMenuItem("괴롭히기");
        teaseMenu.DropDownItems.Add("간지럽히기", null, delegate { Tease("간지럽혀서 깔깔 웃으며 몸을 비틀어", "으하하하! 간지러워~ 그만~!", "tickle", 3200, -2); });
        teaseMenu.DropDownItems.Add("볼 꼬집기", null, delegate { Tease("볼을 쭉 꼬집어서 아파하며 투덜대", "아야야! 볼 아파~ 놓아줘~!", "drag", 2000, -6); });
        teaseMenu.DropDownItems.Add("꿀밤 때리기", null, delegate { Tease("꿀밤을 때려서 머리가 아파 울먹이며 억울해해", "으앙~ 꿀밤 맞았다! 이럴 거야?", "sad", 3000, -10); });
        teaseMenu.DropDownItems.Add("놀리기", null, delegate { Tease("메롱하며 놀려서 약이 올라 씩씩거리며 되받아쳐", "흥! 놀리지 마~ 나도 메롱이다!", "sulk", 3000, -5); });
        menu.Items.Add(teaseMenu);
        menu.Items.Add("상태 보기", null, delegate { pet.Say(pet.Status(), 4000); });
        menu.Items.Add(new ToolStripSeparator());
        climbItem = new ToolStripMenuItem("바닥에만 있기") { CheckOnClick = true };
        climbItem.CheckedChanged += delegate
        {
            climbOn = !climbItem.Checked;
            if (!climbOn && (loc == Loc.Win || loc == Loc.Jump)) { loc = Loc.Fall; vy = 0; }
            SaveSettings();
        };
        menu.Items.Add(climbItem);
        var stillMenu = new ToolStripMenuItem("자리 비우면 가만히");
        int[] stillOpts = { 0, 1, 3, 5, 10, 30 };
        stillItems = new ToolStripMenuItem[stillOpts.Length];
        for (int i = 0; i < stillOpts.Length; i++)
        {
            int mval = stillOpts[i];
            var it = new ToolStripMenuItem(mval == 0 ? "사용 안 함" : mval + "분 동안 입력 없으면") { Tag = mval };
            it.Click += delegate { SetStill(mval); };
            stillItems[i] = it; stillMenu.DropDownItems.Add(it);
        }
        menu.Items.Add(stillMenu);
        menu.Items.Add("크기 조절…", null, delegate { ShowScaleDialog(); });
        hourlyItem = new ToolStripMenuItem("정각 알림") { CheckOnClick = true };
        hourlyItem.CheckedChanged += delegate { hourlyOn = hourlyItem.Checked; SaveSettings(); };
        menu.Items.Add(hourlyItem);
        LoadSettings();
        stillTimer = new System.Windows.Forms.Timer(); stillTimer.Interval = 2000; stillTimer.Tick += delegate { CheckStill(); }; stillTimer.Start();
        hourTimer = new System.Windows.Forms.Timer();
        hourTimer.Interval = 15000;
        hourTimer.Tick += delegate { CheckHour(); };
        hourTimer.Start();
        menu.Items.Add("스프라이트 다시 불러오기", null, delegate
        {
            sprites = SpriteSet.Load(SpriteDir);
            pet.Say(sprites == null ? "이미지 없음 (기본 그림)" : "이미지 불러왔어!");
        });
        menu.Items.Add("업데이트 확인 (v" + AppVersion + ")", null, delegate { CheckUpdate(true); });
        menu.Items.Add("알쓸신잡 듣기", null, delegate { StartTrivia(true); });
        sprites = SpriteSet.Load(SpriteDir);
        ideaTimer = new System.Windows.Forms.Timer();
        ideaTimer.Interval = 45000;
        ideaTimer.Tick += delegate { OnIdea(); };
        ideaTimer.Start();
        var greetTimer = new System.Windows.Forms.Timer(); greetTimer.Interval = 2500;
        greetTimer.Tick += delegate { greetTimer.Stop(); if (pet.Speech == null) pet.Say(GreetLine(), 3500); };
        greetTimer.Start();
        try { string oldExe = Application.ExecutablePath + ".old"; if (File.Exists(oldExe)) File.Delete(oldExe); } catch { }
        var upTimer = new System.Windows.Forms.Timer(); upTimer.Interval = 20000;
        upTimer.Tick += delegate { upTimer.Stop(); CheckUpdate(false); };
        upTimer.Start();
        hideItem = new ToolStripMenuItem("숨기기", null, delegate { ToggleVisible(); });
        menu.Items.Add(hideItem);
        menu.Items.Add("종료", null, delegate { Quit(); });
        menu.Opening += delegate
        {
            sleepItem.Text = pet.Cur == Act.Sleep ? "깨우기" : "재우기";
            hideItem.Text = Visible ? "숨기기" : "보이기";
        };

        try
        {
            // exe 에 내장된 짱구 얼굴 아이콘 (트레이 크기에 맞는 해상도를 고른다)
            using (var rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("DeskPet.ico"))
                tray.Icon = new Icon(rs, SystemInformation.SmallIconSize);
        }
        catch
        {
            using (var ib = new Bitmap(16, 16))
            using (var ig = Graphics.FromImage(ib))
            {
                ig.SmoothingMode = SmoothingMode.AntiAlias;
                ig.FillEllipse(new SolidBrush(Color.FromArgb(255, 195, 138)), 1, 1, 14, 14);
                tray.Icon = Icon.FromHandle(ib.GetHicon());
            }
        }
        tray.Text = AppTitle;
        tray.ContextMenuStrip = menu;
        tray.Visible = true;
        tray.MouseDoubleClick += delegate { ToggleVisible(); };

        timer.Interval = 40;
        timer.Tick += OnTick;
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80000;  // WS_EX_LAYERED
            cp.ExStyle |= 0x80;     // WS_EX_TOOLWINDOW (Alt+Tab 에서 숨김)
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        RefreshAreas(clock.ElapsedMilliseconds);
        Rectangle pa = Screen.PrimaryScreen.WorkingArea;   // 시작은 주 모니터 위에서
        x = pa.Left + pa.Width / 2f;
        y = pa.Top;
        lastMs = clock.ElapsedMilliseconds;
        timer.Start();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        Program.LogInfo("FormClosing reason=" + e.CloseReason);
        base.OnFormClosing(e);
    }

    void ToggleVisible()
    {
        Program.LogInfo("ToggleVisible (현재 Visible=" + Visible + ")");
        if (Visible) { Hide(); }
        else { Show(); lastMs = clock.ElapsedMilliseconds; }
    }

    Font bubbleFont, thoughtFont;
    System.Windows.Forms.Timer ideaTimer;
    readonly Random ideaRnd = new Random();
    bool triviaBusy;
    readonly List<string> recentTrivia = new List<string>();
    static readonly string[] Topics = { "동물", "음식", "우주", "역사", "사람 몸", "언어와 단어", "바다", "날씨", "발명품", "식물", "숫자와 수학", "색깔", "소리", "곤충", "지리", "옛날 물건" };
    static readonly string[] Thoughts = {
        "초코비 먹고 싶다…", "저 창문 열면 뭐가 나올까?", "{호칭}은 지금 뭐 하고 있을까~", "오늘은 땡땡이 치고 싶다…",
        "저기 높은 데 올라가 볼까?", "하품 나온다 후아암~", "심심한데 장난 좀 칠까?", "구름이 솜사탕이면 좋겠다~",
        "내 그림자는 왜 자꾸 따라오지?", "배에서 꼬르륵 소리 났다…", "여기서 낮잠 자면 안 되나?", "{호칭} 뭐 먹는지 몰래 볼까?" };

    void OnIdea()
    {
        ideaTimer.Interval = ideaRnd.Next(150000, 300000);
        if (pet.Still || pet.Speech != null || pet.Dragging || pet.Cur == Act.Sleep || !Visible || loc == Loc.Fall || loc == Loc.Jump) return;
        if (ideaRnd.Next(100) < 45) { StartTrivia(false); return; }
        string c = ChatForm.LoadCallee() ?? "누나";
        pet.Say(Thoughts[ideaRnd.Next(Thoughts.Length)].Replace("{호칭}", c), 6000, true);
    }

    long reactUntil; string reactAnim;
    bool teaseBusy;
    void Tease(string situation, string fallback, string anim, int ms, int moodDelta)
    {
        if (pet.Cur == Act.Sleep) { pet.Say("zZ… (자는 중)"); return; }
        pet.Mood = Math.Max(0, Math.Min(100, pet.Mood + moodDelta));
        reactAnim = anim; reactUntil = Environment.TickCount + ms;
        pet.Say(fallback, ms + 1200);
        if (pet.Mood < 15) { pet.Say("흥! 이제 삐졌어… 놀아줘야 풀려!", 4000); }
        if (teaseBusy) return;
        teaseBusy = true;
        string c = ChatForm.LoadCallee() ?? "누나";
        string ask = "[상황] " + c + "가 나를 " + situation + "는 반응을 해줘. 짱구 말투로 귀엽게, 매번 다르게, 30자 이내 한 문장으로.";
        var t = new Thread(delegate()
        {
            string ans = null;
            try { ans = ChatForm.AskOnce(ask); } catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    teaseBusy = false;
                    if (string.IsNullOrEmpty(ans)) return;
                    ans = ans.Replace("\n", " ");
                    if (ans.Length > 45) ans = ans.Substring(0, 44) + "…";
                    pet.Say(ans, 3500 + ans.Length * 100);
                });
            }
            catch { }
        });
        t.IsBackground = true; t.Start();
    }

    bool tiredBusy;
    static readonly string[] TiredFallback = { "나 너무 졸려서 못 놀아~ 재워줘…", "으아암~ 피곤해서 놀 힘이 없어…", "조금만 자고 놀자~ 응?" };
    void TiredRefuse()
    {
        if (tiredBusy) return;
        string fb = TiredFallback[ideaRnd.Next(TiredFallback.Length)];
        pet.Say(fb, 3500);
        tiredBusy = true;
        string ask = "[상황] 사용자가 같이 놀자고 했는데, 나는 에너지가 바닥나서 너무 졸리고 피곤해. 놀기를 짱구 말투로 귀엽게 거절하고 재워달라고 졸라줘. 매번 다르게, 30자 이내 한 문장으로.";
        var t = new Thread(delegate()
        {
            string ans = null;
            try { ans = ChatForm.AskOnce(ask); } catch { }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    tiredBusy = false;
                    if (string.IsNullOrEmpty(ans)) return;
                    ans = ans.Replace("\n", " ");
                    if (ans.Length > 45) ans = ans.Substring(0, 44) + "…";
                    pet.Say(ans, 3500 + ans.Length * 100);
                });
            }
            catch { }
        });
        t.IsBackground = true; t.Start();
    }

    void StartTrivia(bool manual)
    {
        if (triviaBusy) return;
        if (manual) pet.Say("음… 뭐 알려줄까~", 15000, true);
        triviaBusy = true;
        string topic = Topics[ideaRnd.Next(Topics.Length)];
        string avoid = recentTrivia.Count == 0 ? "" : " 이미 한 얘기는 피해줘: " + string.Join(" / ", recentTrivia.ToArray());
        string ask = "[혼잣말 모드] 지금 '" + topic + "' 주제로, 알아두면 쓸데없이 재밌는 잡학 지식 딱 하나만 혼잣말처럼 말해줘. 사실로 확인되는 것만 말하고, 55자 이내 1~2문장으로 해." + avoid;
        var t = new Thread(delegate()
        {
            string ans = null, err = null;
            try { ans = ChatForm.AskOnce(ask); } catch (Exception ex) { err = ex.Message; }
            try
            {
                BeginInvoke((MethodInvoker)delegate
                {
                    triviaBusy = false;
                    if (ans == null || ans.Length == 0)
                    {
                        if (manual) pet.Say(err != null ? "엥, 생각이 안 나~" : "우클릭 → AI 키 설정부터 해줘~", 3500, true);
                        else if (pet.Speech == null) pet.Say(Thoughts[ideaRnd.Next(Thoughts.Length)].Replace("{호칭}", ChatForm.LoadCallee() ?? "누나"), 6000, true);
                        return;
                    }
                    ans = ans.Replace("\n", " ");
                    if (ans.Length > 62) { int cut = ans.LastIndexOfAny(new[] { '.', '!', '?', '~' }, 60); ans = cut > 18 ? ans.Substring(0, cut + 1) : ans.Substring(0, 60) + "…"; }
                    recentTrivia.Add(ans.Length > 30 ? ans.Substring(0, 30) : ans);
                    while (recentTrivia.Count > 6) recentTrivia.RemoveAt(0);
                    pet.Say(ans, 4000 + ans.Length * 110, true);
                });
            }
            catch { }
        });
        t.IsBackground = true; t.Start();
    }

    ChatForm chat;
    static string GreetLine()
    {
        string c = ChatForm.LoadCallee() ?? "누나";
        return c == "누나" ? "이쁜 누나다~!" : c + " 왔다~!";
    }
    void OpenChat()
    {
        if (!ChatForm.EnsureProfile(false)) return;
        if (chat == null || chat.IsDisposed) chat = new ChatForm(pet);
        pet.Say(GreetLine(), 3000);
        chat.Show(); chat.ForceFront();
    }

    const string AppVersion = "1.5.0";
    const string AppTitle = "LeeRoa's DeskPet";
    const string UpdateRepo = "LeeRoa/desk-pet";
    bool updating;
    static int[] ParseVer(string v)
    {
        v = (v ?? "").Trim().TrimStart('v', 'V');
        var parts = v.Split('.'); var r = new int[3];
        for (int i = 0; i < 3 && i < parts.Length; i++) int.TryParse(parts[i], out r[i]);
        return r;
    }
    static bool IsNewer(string latest, string cur)
    {
        var a = ParseVer(latest); var b = ParseVer(cur);
        for (int i = 0; i < 3; i++) { if (a[i] != b[i]) return a[i] > b[i]; }
        return false;
    }
    void CheckUpdate(bool manual)
    {
        if (updating) return;
        updating = true;
        var th = new Thread(delegate()
        {
            string tag = null, url = null, zipUrl = null, err = null;
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                var req = (HttpWebRequest)WebRequest.Create("https://api.github.com/repos/" + UpdateRepo + "/releases/latest");
                req.UserAgent = "DeskPet"; req.Timeout = 10000;
                string body;
                using (var rs = req.GetResponse().GetResponseStream()) using (var sr = new StreamReader(rs, Encoding.UTF8)) body = sr.ReadToEnd();
                var js = new System.Web.Script.Serialization.JavaScriptSerializer();
                var o = js.DeserializeObject(body) as Dictionary<string, object>;
                tag = (string)o["tag_name"];
                foreach (object a in (System.Collections.IEnumerable)o["assets"])
                {
                    var d = (Dictionary<string, object>)a;
                    if ((string)d["name"] == "DeskPet.exe") url = (string)d["browser_download_url"];
                    if ((string)d["name"] == "DeskPet.zip") zipUrl = (string)d["browser_download_url"];
                }
            }
            catch (Exception ex) { err = ex.Message; }
            Program.LogInfo("update check: tag=" + tag + " url=" + (url != null) + " err=" + err + " cur=" + AppVersion);
            BeginInvoke(new Action(delegate()
            {
                updating = false;
                if (err != null) { if (manual) pet.Say("업데이트 확인 실패… 인터넷을 확인해줘", 4000); return; }
                // 같은 버전인데 이미지(sprites)가 이 버전 것이 아니면(예: 예전 업데이트가 exe 만 교체함) 이미지만 받는다
                if (tag != null && zipUrl != null && !IsNewer(tag, AppVersion) && !IsNewer(AppVersion, tag) && ReadSpritesVer() != AppVersion)
                { SyncSprites(zipUrl, manual); return; }
                if (tag == null || (url == null && zipUrl == null) || !IsNewer(tag, AppVersion)) { if (manual) pet.Say("최신 버전이야! (v" + AppVersion + ")", 3500); return; }
                if (MessageBox.Show("새 버전 " + tag + " 이(가) 있어요. (현재 v" + AppVersion + ")\n지금 업데이트하고 다시 시작할까요?", "DeskPet 업데이트", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
                DoUpdate(zipUrl, url, tag);
            }));
        });
        th.IsBackground = true; th.Start();
    }
    static string SpritesVerFile { get { return Path.Combine(SpriteDir, ".ver"); } }
    static string ReadSpritesVer()
    {
        try { return File.Exists(SpritesVerFile) ? File.ReadAllText(SpritesVerFile).Trim() : ""; } catch { return ""; }
    }
    /// <summary>DeskPet.zip 안의 sprites 폴더를 풀어 넣는다. zip 에 들어 있는 동작 폴더는 통째로 교체하고, 없는 폴더(직접 만든 것)는 건드리지 않는다.</summary>
    static void InstallSprites(ZipArchive z, string ver)
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory, sp = Path.GetFullPath(SpriteDir) + Path.DirectorySeparatorChar;
        var dirs = new HashSet<string>();
        foreach (ZipArchiveEntry e in z.Entries)
        {
            string[] parts = e.FullName.Replace('\\', '/').Split('/');
            if (parts.Length >= 3 && parts[0] == "sprites") dirs.Add(parts[1]);
        }
        foreach (string d in dirs) { string dp = Path.Combine(SpriteDir, d); if (Directory.Exists(dp)) Directory.Delete(dp, true); }
        foreach (ZipArchiveEntry e in z.Entries)
        {
            string n = e.FullName.Replace('\\', '/');
            if (!n.StartsWith("sprites/") || e.Name.Length == 0) continue;
            string dest = Path.GetFullPath(Path.Combine(baseDir, n.Replace('/', Path.DirectorySeparatorChar)));
            if (!dest.StartsWith(sp, StringComparison.OrdinalIgnoreCase)) continue;
            Directory.CreateDirectory(Path.GetDirectoryName(dest));
            e.ExtractToFile(dest, true);
        }
        File.WriteAllText(SpritesVerFile, ver);
    }
    void SyncSprites(string zipUrl, bool manual)
    {
        var th = new Thread(delegate()
        {
            string err = null, tmp = Path.Combine(Path.GetTempPath(), "deskpet_sprites.zip");
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
                using (var wc = new WebClient()) { wc.Headers["User-Agent"] = "DeskPet"; wc.DownloadFile(zipUrl, tmp); }
                using (var z = ZipFile.OpenRead(tmp)) InstallSprites(z, AppVersion);
            }
            catch (Exception ex) { err = ex.Message; }
            try { File.Delete(tmp); } catch { }
            Program.LogInfo("sprites sync: err=" + err);
            BeginInvoke(new Action(delegate()
            {
                if (err != null) { if (manual) pet.Say("이미지 업데이트 실패… 다음에 다시 해볼게", 4000); return; }
                sprites = SpriteSet.Load(SpriteDir);
                pet.Say("새 이미지를 받았어!", 3500);
            }));
        });
        th.IsBackground = true; th.Start();
    }
    void DoUpdate(string zipUrl, string url, string ver)
    {
        string exe = Application.ExecutablePath, tmp = exe + ".new", old = exe + ".old";
        try
        {
            pet.Say("업데이트 받는 중…", 4000);
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            if (zipUrl != null)
            {
                string ztmp = exe + ".zip";
                using (var wc = new WebClient()) { wc.Headers["User-Agent"] = "DeskPet"; wc.DownloadFile(zipUrl, ztmp); }
                using (var z = ZipFile.OpenRead(ztmp))
                {
                    ZipArchiveEntry ee = z.GetEntry("DeskPet.exe");
                    if (ee == null) throw new Exception("업데이트 파일에 DeskPet.exe 가 없어요");
                    ee.ExtractToFile(tmp, true);
                    InstallSprites(z, ver.Trim().TrimStart('v', 'V'));
                }
                File.Delete(ztmp);
            }
            else
                using (var wc = new WebClient()) { wc.Headers["User-Agent"] = "DeskPet"; wc.DownloadFile(url, tmp); }
            if (new FileInfo(tmp).Length < 30000) throw new Exception("다운로드 파일이 이상해요");
            if (File.Exists(old)) File.Delete(old);
            File.Move(exe, old);          // 실행 중인 exe 도 이름은 바꿀 수 있다
            File.Move(tmp, exe);
            var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & start \"\" \"" + exe + "\"");
            psi.CreateNoWindow = true; psi.UseShellExecute = false;
            Process.Start(psi);
            Quit();
        }
        catch (Exception ex)
        {
            try { if (!File.Exists(exe) && File.Exists(old)) File.Move(old, exe); } catch { }
            MessageBox.Show("업데이트 실패: " + ex.Message, "DeskPet");
        }
    }
    void Quit()
    {
        Program.LogInfo("Quit() 호출됨\r\n" + Environment.StackTrace);
        pet.Save();
        tray.Visible = false;
        Application.Exit();
    }

    void OnTick(object sender, EventArgs e)
    {
        long now = clock.ElapsedMilliseconds;
        int dt = (int)Math.Min(now - lastMs, 60000);
        lastMs = now;
        pet.Tick(dt);

        if (now - lastSave > 30000) { pet.Save(); lastSave = now; }

        if (!Visible) { timer.Interval = 1000; return; }

        RefreshAreas(now);
        float step = Math.Min(dt, 100);
        bool moving = pet.Dragging;
        Surf curSurf = Surf.Top;

        if (pet.Dragging)
        {
            // 잡혀 있는 동안은 일단 낙하 상태로 취급 (놓으면 떨어진다)
            loc = Loc.Fall; vy = 0;
            x = Left; y = Top;
            face = pet.Dir; targetAngle = 0;
            // 붕 떠 있는 동안 "으아아아~" 소리가 길어졌다 짧아졌다 한다
            int na = 3 + (int)((now / 170) % 5);
            pet.Say(dragTpl.Replace("{A}", new string('아', na)), 500);
        }
        else
        {
            if (climbOn && now - lastEnum > 300) RefreshWindows(now);
            if (pet.WantJump)
            {
                pet.WantJump = false;
                if (climbOn && pet.Cur != Act.Sleep && loc != Loc.Jump && loc != Loc.Fall) TryJump();
            }

            Rectangle r;
            switch (loc)
            {
                case Loc.Floor:
                    {
                        if (!AnyAreaX(x + W / 2f))
                        {
                            // 모니터 구성이 바뀌었거나 화면 밖이면 가장 가까운 모니터 안으로
                            Rectangle na = AreaAt(x + W / 2f, y + GroundY - 2);
                            x = Math.Max(na.Left, Math.Min(na.Right - 1, x + W / 2f)) - W / 2f;
                        }
                        if (pet.Cur == Act.Walk)
                        {
                            float nx = x + pet.Dir * 70f * S * step / 1000f;
                            // 옆 모니터가 이어져 있으면 넘어가고, 막다른 끝이면 돌아선다
                            if (AnyAreaX(nx + W / 2f)) x = nx; else pet.Dir = -pet.Dir;
                            moving = true;
                        }
                        float ft = FloorTopAt(x);
                        face = pet.Dir; targetAngle = 0;
                        if (ft > y + 1) { loc = Loc.Fall; vy = 0; break; }   // 옆 모니터 바닥이 더 낮으면 떨어진다
                        y = ft; vy = 0;
                    }
                    break;

                case Loc.Win:
                    if (!climbOn || !RectOf(curWin, out r)) { loc = Loc.Fall; vy = 0; break; }
                    if (pet.Cur == Act.Walk)
                    {
                        p += pet.Dir * 70f * S * step / 1000f;
                        moving = true;
                    }
                    float perim = 2f * (r.Width + r.Height);
                    p = ((p % perim) + perim) % perim;
                    Place(r, p, out x, out y, out curSurf);
                    if (!VisibleSpot(x, y))
                    {
                        // 화면 밖(창이 화면 위/옆으로 벗어난 자리)이면 보이는 자리까지 빨리 걸어 나온다
                        offScreenTicks++;
                        p += (pet.Dir == 0 ? 1 : pet.Dir) * 260f * S * step / 1000f;
                        p = ((p % perim) + perim) % perim;
                        Place(r, p, out x, out y, out curSurf);
                        if (offScreenTicks > 150)
                        {
                            // 한참 못 나오면 화면 안으로 끌어내려 떨어뜨린다
                            offScreenTicks = 0;
                            Rectangle na = AreaAt(x + W / 2f, y + GroundY);
                            x = Math.Max(na.Left, Math.Min(na.Right - W, x));
                            y = na.Top + 10 * S;
                            loc = Loc.Fall; vy = 0;
                            break;
                        }
                    }
                    else offScreenTicks = 0;
                    face = curSurf == Surf.Bottom ? -pet.Dir : pet.Dir;   // 아래쪽에서는 시계방향 = 화면 왼쪽
                    targetAngle = curSurf == Surf.Right ? 90f : curSurf == Surf.Left ? -90f : 0f;
                    moving = true;   // 창이 움직일 수 있으니 계속 따라간다
                    break;

                case Loc.Jump:
                    jt += step / 650f;
                    if (!RectOf(jWin, out r)) { loc = Loc.Fall; vy = 0; break; }
                    float ex, ey; Surf es;
                    Place(r, jP, out ex, out ey, out es);
                    float k = Math.Min(jt, 1f);
                    x = jStart.X + (ex - jStart.X) * k;
                    y = jStart.Y + (ey - jStart.Y) * k - (float)Math.Sin(Math.PI * k) * 80f * S;
                    face = ex >= jStart.X ? 1 : -1;
                    targetAngle = 0;
                    moving = true;
                    if (jt >= 1f) { loc = Loc.Win; curWin = jWin; p = jP; }
                    break;

                default: // Fall
                    {
                        float prevFeet = y + GroundY;
                        vy += 0.7f * S * step / 33f;
                        if (vy > 4.5f * S) vy = 4.5f * S;   // 천천히 떨어지도록 최고 속도 제한
                        y += vy * step / 33f;
                        float feet = y + GroundY, cxp = x + W / 2f;
                        face = pet.Dir; targetAngle = 0; moving = true;

                        // 아래에 창 윗면이 있으면 그 위에 착지
                        if (climbOn)
                        {
                            bool landed = false;
                            float bestTop = float.MaxValue; WinInfo best = new WinInfo();
                            foreach (WinInfo w in wins)
                                if (w.R.Top >= prevFeet - 2 && w.R.Top <= feet && w.R.Top < bestTop
                                    && cxp >= w.R.Left + 10 * S && cxp <= w.R.Right - 10 * S)
                                { bestTop = w.R.Top; best = w; landed = true; }
                            if (landed)
                            {
                                loc = Loc.Win; curWin = best.H; p = cxp - best.R.Left; vy = 0;
                                break;
                            }
                        }
                        float landY = FloorTopAt(x);
                        if (y >= landY) { y = landY; vy = 0; loc = Loc.Floor; }
                    }
                    break;
            }
            Location = new Point((int)x, (int)y);
        }
        surf = curSurf;

        // 몸 회전을 부드럽게 보간
        angle += (targetAngle - angle) * Math.Min(1f, step / 90f);
        if (Math.Abs(targetAngle - angle) < 0.5f) angle = targetAngle;

        Draw(now);
        Present();

        // 움직일 때만 빠르게, 가만히 있을 땐 느리게 (CPU 절약)
        bool animating = moving || pet.Cur == Act.Play || pet.Cur == Act.Eat || pet.Speech != null;
        if (animating) timer.Interval = (loc == Loc.Win && pet.Cur != Act.Walk && pet.Speech == null && pet.Cur != Act.Play && pet.Cur != Act.Eat) ? 80 : 40;
        else timer.Interval = pet.Cur == Act.Sleep ? 250 : 160;
    }

    // ---- 다른 창 탐색 ----
    static readonly HashSet<string> SkipClasses = new HashSet<string>
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "Windows.UI.Core.CoreWindow"
    };

    bool RectOf(IntPtr h, out Rectangle r)
    {
        r = Rectangle.Empty;
        if (h == IntPtr.Zero || !IsWindowVisible(h) || IsIconic(h)) return false;
        int cloaked;
        if (DwmGetWindowAttribute(h, 14, out cloaked, 4) == 0 && cloaked != 0) return false;
        RECT rc;
        if (DwmGetWindowAttribute(h, 9, out rc, 16) != 0) return false;   // DWMWA_EXTENDED_FRAME_BOUNDS
        r = Rectangle.FromLTRB(rc.Left, rc.Top, rc.Right, rc.Bottom);
        return r.Width > 0 && r.Height > 0;
    }

    /// <summary>화면에 보이는 일반 창들 중 올라탈 만한 것만 모은다 (z-order 위에서 아래로).</summary>
    void RefreshWindows(long now)
    {
        lastEnum = now;
        var list = new List<WinInfo>();
        var above = new List<Rectangle>();   // 더 위에 있는 창들 (가림 판정용)
        IntPtr self = Handle;
        var sb = new StringBuilder(64);

        EnumProc cb = delegate(IntPtr h, IntPtr l)
        {
            if (h == self) return true;
            Rectangle r;
            if (!RectOf(h, out r)) return true;
            if (GetWindowTextLength(h) == 0) return true;
            int ex = GetWindowLong(h, -20);
            if ((ex & 0x80) != 0 && (ex & 0x40000) == 0) return true;   // TOOLWINDOW (APPWINDOW 아닌 것)
            if ((ex & 0x08000000) != 0) return true;                    // NOACTIVATE
            sb.Length = 0;
            GetClassName(h, sb, 64);
            if (SkipClasses.Contains(sb.ToString())) return true;

            bool hidden = false;
            foreach (Rectangle a in above) if (a.Contains(r)) { hidden = true; break; }
            above.Add(r);   // 못 올라타는 큰 창도 아래 창들을 가린다
            if (hidden) return true;

            bool bigEnough = r.Width >= 150 * S && r.Height >= 100 * S;
            Rectangle mon = MonitorOf(r);   // 그 창이 있는 모니터 기준으로 "화면 가득 찬 창"인지 판단
            bool full = !mon.IsEmpty && r.Width * (float)r.Height >= mon.Width * (float)mon.Height * 0.85f;
            if (bigEnough && !full && !mon.IsEmpty)
            {
                var wi = new WinInfo(); wi.H = h; wi.R = r;
                list.Add(wi);
            }
            return true;
        };
        EnumWindows(cb, IntPtr.Zero);
        GC.KeepAlive(cb);
        wins = list;
    }

    /// <summary>창 r의 테두리 위 p 지점에 붙었을 때의 펫 창 좌상단 좌표와 면을 계산.</summary>
    void Place(Rectangle r, float pp, out float fx, out float fy, out Surf sf)
    {
        float w = r.Width, h = r.Height;
        if (pp < w)                 // 윗면: 서서 걷기
        { sf = Surf.Top; fx = r.Left + pp - W / 2f; fy = r.Top - GroundY; }
        else if (pp < w + h)        // 오른쪽 벽: 기어 내려가기 (발이 벽을 향함)
        { sf = Surf.Right; fx = r.Right - W / 2f + D; fy = r.Top + (pp - w) - H / 2f; }
        else if (pp < 2 * w + h)    // 아랫면: 손으로 매달리기
        { sf = Surf.Bottom; fx = r.Right - (pp - w - h) - W / 2f; fy = r.Bottom - BarY; }
        else                        // 왼쪽 벽: 기어 올라가기
        { sf = Surf.Left; fx = r.Left - W / 2f - D; fy = r.Bottom - (pp - 2 * w - h) - H / 2f; }
    }

    /// <summary>다른 창으로 점프. 이미 창에 붙어 있으면 가끔 손을 놓고 떨어진다.</summary>
    void TryJump()
    {
        if (loc == Loc.Win && rnd.Next(100) < 35)
        {
            loc = Loc.Fall; vy = 0;
            pet.Say("으악!");
            return;
        }
        var cands = new List<WinInfo>();
        foreach (WinInfo w in wins) if (!(loc == Loc.Win && w.H == curWin)) cands.Add(w);
        if (cands.Count == 0) return;

        WinInfo t = cands[rnd.Next(cands.Count)];
        Rectangle r = t.R;
        float m = 40 * S, w2 = r.Width, h2 = r.Height;
        bool topOk = r.Top - 100 * S > MonitorOf(r).Top;     // 머리가 화면 밖으로 안 나갈 때만
        bool wallOk = h2 >= 180 * S;
        int roll = rnd.Next(100);
        float pp;
        if (roll < 55 && topOk) pp = Rnd(m, w2 - m);
        else if (roll < 80) pp = w2 + h2 + Rnd(m, w2 - m);                       // 아랫면 매달리기
        else if (roll < 90 && wallOk) pp = w2 + Rnd(m, h2 - m);                  // 오른쪽 벽
        else if (wallOk) pp = 2 * w2 + h2 + Rnd(m, h2 - m);                      // 왼쪽 벽
        else pp = w2 + h2 + Rnd(m, w2 - m);

        jStart = new PointF(x, y);
        jt = 0; jWin = t.H; jP = pp; loc = Loc.Jump;
        pet.Say("얍!", 1200);
    }

    float Rnd(float a, float b) { return b <= a ? a : a + (float)rnd.NextDouble() * (b - a); }

    // ---- 마우스 ----
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        mouseDown = true; moved = false;
        downScreen = Cursor.Position;
        grab = new Point(downScreen.X - Left, downScreen.Y - Top);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (!mouseDown) return;
        var p = Cursor.Position;
        if (!moved && (Math.Abs(p.X - downScreen.X) > 4 || Math.Abs(p.Y - downScreen.Y) > 4))
        {
            moved = true;
            pet.Dragging = true;
            dragTpl = DragTemplates[dragRnd.Next(DragTemplates.Length)];
            timer.Interval = 30;
        }
        if (moved) Location = new Point(p.X - grab.X, p.Y - grab.Y);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Right) { menu.Show(Cursor.Position); return; }
        if (e.Button != MouseButtons.Left) return;
        mouseDown = false;
        if (moved) { pet.Dragging = false; x = Left; y = Top; vy = 0; pet.Say("으아아~ 떨어진다~!", 2200); }
        else pet.Say(pet.Status(), 3500);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) pet.Say("히히, 간지러워!");
    }

    /// <summary>미리보기: 여러 자세를 PNG 한 장으로 저장한다 (화면에 창을 띄우지 않는다).</summary>
    public void RenderSheet(string path)
    {
        tray.Visible = false;
        string[] names = { "idle", "walk", "play", "eat", "sleep", "sad", "hang", "wall", "drag" };
        const int cols = 5;
        int rows = (names.Length + cols - 1) / cols;
        using (var sheet = new Bitmap(cols * W, rows * H, PixelFormat.Format32bppArgb))
        using (var sg = Graphics.FromImage(sheet))
        {
            sg.Clear(Color.FromArgb(236, 241, 250));
            for (int i = 0; i < names.Length; i++)
            {
                // 기본 상태로 되돌린 뒤 자세별로 값을 바꾼다
                pet.Cur = Act.Idle; pet.Dragging = false; pet.Speech = null;
                pet.Fullness = 80; pet.Mood = 80; pet.Energy = 90;
                loc = Loc.Floor; surf = Surf.Top; angle = 0; face = 1;
                switch (names[i])
                {
                    case "walk": pet.Cur = Act.Walk; face = -1; break;
                    case "play": pet.Cur = Act.Play; pet.Say("야호~!"); break;
                    case "eat": pet.Cur = Act.Eat; break;
                    case "sleep": pet.Cur = Act.Sleep; break;
                    case "sad": pet.Mood = 10; pet.Fullness = 10; pet.Say("배고파…"); break;
                    case "hang": loc = Loc.Win; surf = Surf.Bottom; pet.Cur = Act.Walk; face = -1; break;
                    case "wall": loc = Loc.Win; surf = Surf.Right; angle = 90; pet.Cur = Act.Walk; break;
                    case "drag": pet.Dragging = true; pet.Say("으악!"); break;
                }
                Draw(900);
                sg.DrawImage(bmp, (i % cols) * W, (i / cols) * H);
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    /// <summary>미리보기: 걷기 한 사이클(560ms)을 8프레임으로 나눠 한 줄로 저장한다.</summary>
    public void RenderBubbles(string path)
    {
        tray.Visible = false;
        string[] texts = { "히히, 간지러워!", "초코비 먹고 싶다…", "문어는 심장이 세 개나 있대~ 신기하지?", "꿀은 절대 상하지 않아서 이집트 무덤에서도 먹을 수 있었대. 헤헤" };
        bool[] th = { false, true, false, true };
        using (var sheet = new Bitmap(4 * W, H, PixelFormat.Format32bppArgb))
        using (var sg = Graphics.FromImage(sheet))
        {
            sg.Clear(Color.FromArgb(236, 241, 250));
            for (int i = 0; i < 4; i++)
            {
                pet.Cur = Act.Idle; pet.Dragging = false; pet.Fullness = 80; pet.Mood = 80; pet.Energy = 90;
                loc = Loc.Floor; surf = Surf.Top; angle = 0; face = 1;
                pet.Say(texts[i], 60000, th[i]);
                Draw(0);
                sg.DrawImage(bmp, i * W, 0);
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    public void RenderWalk(string path)
    {
        tray.Visible = false;
        const int n = 8;
        using (var sheet = new Bitmap(n * W, H, PixelFormat.Format32bppArgb))
        using (var sg = Graphics.FromImage(sheet))
        {
            sg.Clear(Color.FromArgb(236, 241, 250));
            for (int i = 0; i < n; i++)
            {
                pet.Cur = Act.Walk; pet.Dragging = false; pet.Speech = null;
                pet.Fullness = 80; pet.Mood = 80; pet.Energy = 90;
                loc = Loc.Floor; surf = Surf.Top; angle = 0; face = 1;
                Draw(i * (560 / n));
                sg.DrawImage(bmp, i * W, 0);
            }
            sheet.Save(path, ImageFormat.Png);
        }
    }

    /// <summary>현재 상태에 맞는 스프라이트를 그린다. 그릴 이미지가 없으면 false.</summary>
    string dragTpl = "으{A}~!";
    static readonly string[] DragTemplates = { "으{A}~!", "어{A}~!", "놔줘~ 으{A}~!", "높아~ 으{A}~!", "우와{A}~!" };
    readonly Random dragRnd = new Random();
    int variantSeq = -1; string variantBase, variantName;
    readonly Random variantRnd = new Random();
    bool prevSleeping; long wakeStart = -100000;   // 자다 깨면 wake 동작(앉았다가 기지개)을 한 번 재생한다
    bool DrawSprite(long t, bool hang)
    {
        string name;
        bool nowSleeping = pet.Cur == Act.Sleep;
        if (prevSleeping && !nowSleeping && sprites.Anims.ContainsKey("wake")) wakeStart = Environment.TickCount;
        prevSleeping = nowSleeping;
        bool waking = Environment.TickCount - wakeStart < 2400;
        if (waking && !pet.Dragging && !hang && loc != Loc.Jump && loc != Loc.Fall) name = "wake";
        else if (!pet.Dragging && Environment.TickCount < reactUntil && reactAnim != null) name = reactAnim;
        else if (pet.Dragging) name = "drag";
        else if (hang) name = "hang";
        else if (loc == Loc.Jump || loc == Loc.Fall) name = "fall";
        else if (pet.Cur == Act.Sleep || (pet.Still && pet.Cur == Act.Idle)) name = "sleep";   // 자리 비움: 자는 모습만(실제로 자는 건 아님)
        else if (pet.Cur == Act.Eat) name = "eat";
        else if (pet.Cur == Act.Play) name = "play";
        else if (pet.Cur == Act.Walk) name = "walk";
        else if (pet.Fullness < 25 || pet.Mood < 25) name = "sad";
        else name = "idle";

        if (name == "walk" || name == "play" || name == "sad")
        {
            if (pet.ModeSeq != variantSeq || variantBase != name)
            {
                variantSeq = pet.ModeSeq; variantBase = name;
                string[] vs = sprites.Variants(name);
                variantName = vs.Length > 0 ? vs[variantRnd.Next(vs.Length)] : name;
                string[] lines;
                if (sprites.Says.TryGetValue(variantName, out lines) && lines.Length > 0 && (pet.Speech == null || !pet.Thought))
                    pet.Say(lines[variantRnd.Next(lines.Length)].Trim(), 3200);
            }
            name = variantName;
        }
        float fps;
        Bitmap[] fr = sprites.Get(name, out fps);
        if (fr == null) return false;
        Bitmap img = name == "wake" ? fr[Math.Min(fr.Length - 1, (int)((Environment.TickCount - wakeStart) * fps / 1000f))]
                                     : fr[(int)((long)(t * fps / 1000f) % fr.Length)];

        // 모든 동작을 같은 배율로 그린다 (기준: idle 첫 프레임의 높이)
        float k = sprites.Height * S / sprites.Anims["idle"][0].Height;
        float w = img.Width * k, h = img.Height * k;
        float maxW = W - 6 * S;
        if (w > maxW) { h *= maxW / w; w = maxW; }

        bool fallish = name == "drag" || name == "fall";
        float x = W / 2f - w / 2;
        float y = hang ? BarY : GroundY - h - (fallish ? 8f * S : 0f);   // 매달릴 땐 이미지 위쪽(손)이 모서리에 닿는다

        if (!hang && !fallish)
            using (var sh = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
                g.FillEllipse(sh, W / 2f - w * 0.35f, GroundY - 4f * S, w * 0.7f, 8f * S);

        g.InterpolationMode = sprites.Smooth ? InterpolationMode.HighQualityBicubic : InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        bool flip = sprites.FacesRight ? face < 0 : face > 0;
        if (!flip) g.DrawImage(img, x, y, w, h);
        else g.DrawImage(img, new[] { new PointF(x + w, y), new PointF(x, y), new PointF(x + w, y + h) });
        return true;
    }

    static Rectangle ContentBounds(Bitmap b)
    {
        var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var buf = new byte[Math.Abs(data.Stride) * b.Height];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            int minX = b.Width, minY = b.Height, maxX = -1, maxY = -1;
            for (int yy = 0; yy < b.Height; yy++)
                for (int xx = 0; xx < b.Width; xx++)
                    if (buf[yy * data.Stride + xx * 4 + 3] > 8)
                    {
                        if (xx < minX) minX = xx; if (xx > maxX) maxX = xx;
                        if (yy < minY) minY = yy; if (yy > maxY) maxY = yy;
                    }
            return maxX < 0 ? new Rectangle(0, 0, 1, 1) : Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
        }
        finally { b.UnlockBits(data); }
    }

    /// <summary>지금 코드로 그린 캐릭터를 sprites 폴더 형식(PNG 프레임 + config.txt)으로 내보낸다.</summary>
    public void ExportSprites(string dir)
    {
        tray.Visible = false;
        sprites = null; exporting = true;
        string[] names = { "idle", "walk", "play", "eat", "sleep", "sad", "drag", "hang" };
        int[] counts = { 4, 8, 6, 4, 4, 2, 4, 4 };
        int[] periods = { 1200, 560, 600, 680, 1600, 600, 500, 1000 };
        var ci = CultureInfo.InvariantCulture;
        var cfg = new StringBuilder();
        float idleH = 0;
        Directory.CreateDirectory(dir);

        for (int a = 0; a < names.Length; a++)
        {
            var frames = new List<Bitmap>();
            for (int i = 0; i < counts[a]; i++)
            {
                pet.Cur = Act.Idle; pet.Dragging = false; pet.Speech = null;
                pet.Fullness = 80; pet.Mood = 80; pet.Energy = 90;
                loc = Loc.Floor; surf = Surf.Top; angle = 0; face = 1;
                switch (names[a])
                {
                    case "walk": pet.Cur = Act.Walk; break;
                    case "play": pet.Cur = Act.Play; break;
                    case "eat": pet.Cur = Act.Eat; break;
                    case "sleep": pet.Cur = Act.Sleep; break;
                    case "sad": pet.Mood = 10; pet.Fullness = 10; break;
                    case "drag": pet.Dragging = true; break;
                    case "hang": loc = Loc.Win; surf = Surf.Bottom; break;
                }
                Draw(1000 + i * periods[a] / counts[a]);
                frames.Add(new Bitmap(bmp));
            }

            // 동작 안의 모든 프레임이 같은 크기/기준점을 갖도록 공통 영역으로 자른다
            Rectangle u = Rectangle.Empty;
            foreach (Bitmap f in frames) { Rectangle r = ContentBounds(f); u = u.IsEmpty ? r : Rectangle.Union(u, r); }
            u.Inflate(2, 2);
            u.Intersect(new Rectangle(0, 0, W, H));

            string animDir = Path.Combine(dir, names[a]);
            Directory.CreateDirectory(animDir);
            for (int i = 0; i < frames.Count; i++)
            {
                using (var crop = new Bitmap(u.Width, u.Height, PixelFormat.Format32bppArgb))
                using (var cg = Graphics.FromImage(crop))
                {
                    cg.DrawImage(frames[i], new Rectangle(0, 0, u.Width, u.Height), u, GraphicsUnit.Pixel);
                    crop.Save(Path.Combine(animDir, (i + 1) + ".png"), ImageFormat.Png);
                }
                frames[i].Dispose();
            }
            if (names[a] == "idle") idleH = u.Height / S;
            cfg.AppendLine("fps." + names[a] + "=" + (counts[a] * 1000f / periods[a]).ToString("0.#", ci));
        }

        File.WriteAllText(Path.Combine(dir, "config.txt"),
            "# 화면에 그릴 높이: idle 첫 프레임이 이 높이(px)가 되고, 다른 동작도 같은 배율로 그려진다\r\n" +
            "height=" + idleH.ToString("0", ci) + "\r\n" +
            "# 1 = 부드럽게 확대, 0 = 도트 그림처럼 각지게 확대\r\n" +
            "smooth=1\r\n" +
            "# 이미지 속 캐릭터가 바라보는 방향 (right / left)\r\n" +
            "faces=right\r\n" +
            "# 동작별 초당 프레임 수\r\n" + cfg.ToString());
        exporting = false;
    }

    // ---- 그리기 ----
    protected override void OnPaintBackground(PaintEventArgs e) { }
    protected override void OnPaint(PaintEventArgs e) { }

    void Present()
    {
        IntPtr screenDc = GetDC(IntPtr.Zero);
        IntPtr memDc = CreateCompatibleDC(screenDc);
        IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
        IntPtr old = SelectObject(memDc, hBmp);
        try
        {
            var size = new SIZE { cx = W, cy = H };
            var src = new POINT();
            var dst = new POINT { x = Left, y = Top };
            var blend = new BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, 2);
        }
        finally
        {
            SelectObject(memDc, old);
            DeleteObject(hBmp);
            DeleteDC(memDc);
            ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    // ---- 캐릭터 색 (밝은 파스텔) ----
    static readonly Color Ink = Color.FromArgb(104, 66, 48);           // 윤곽선 (진한 갈색)
    static readonly Color Skin = Color.FromArgb(255, 222, 190);
    static readonly Color Hair = Color.FromArgb(52, 48, 56);           // 까만 머리
    static readonly Color HairDark = Color.FromArgb(24, 22, 28);
    static readonly Color Shirt = Color.FromArgb(240, 96, 84);         // 빨간 티셔츠
    static readonly Color Shorts = Color.FromArgb(255, 216, 77);       // 노란 반바지
    static readonly Color Shoe = Color.FromArgb(246, 244, 238);        // 흰 신발
    static readonly Color BrowColor = Color.FromArgb(40, 30, 28);
    static readonly Color MouthIn = Color.FromArgb(232, 122, 140);

    static void Oval(Graphics g, Brush b, float x, float y, float w, float h) { g.FillEllipse(b, x, y, w, h); }

    /// <summary>팔/다리: 윤곽선 위에 살색을 덧그린다. r > 0 이면 끝에 손(동그라미)을 그린다.</summary>
    void Limb(Pen outer, Pen inner, Brush fill, Pen line, float x1, float y1, float x2, float y2, float r)
    {
        g.DrawLine(outer, x1, y1, x2, y2);
        g.DrawLine(inner, x1, y1, x2, y2);
        if (r > 0)
        {
            Oval(g, fill, x2 - r, y2 - r, 2 * r, 2 * r);
            g.DrawEllipse(line, x2 - r, y2 - r, 2 * r, 2 * r);
        }
    }

    void Draw(long t)
    {
        g.Clear(Color.Transparent);
        float s = S;   // 크기 고정 (성장 없음)
        float groundY = H - 10 * S;
        float cx = W / 2f;
        bool sleeping = pet.Cur == Act.Sleep, eating = pet.Cur == Act.Eat, playing = pet.Cur == Act.Play;
        bool walking = pet.Cur == Act.Walk;
        bool hang = loc == Loc.Win && surf == Surf.Bottom;   // 창 아래 모서리에 매달린 자세
        bool dragged = pet.Dragging;
        bool dangle = hang || dragged;
        bool hungry = pet.Fullness < 25, sad = pet.Mood < 25;

        // 벽을 탈 때는 몸 전체를 회전, 매달릴 때는 좌우로 살랑살랑
        var saved = g.Save();
        if (Math.Abs(angle) > 0.5f)
        {
            g.TranslateTransform(W / 2f, H / 2f);
            g.RotateTransform(angle);
            g.TranslateTransform(-W / 2f, -H / 2f);
        }
        float sway = hang ? (float)Math.Sin(t / 500.0) * 3f * s : 0f;
        if (hang) g.TranslateTransform(sway, 0);

        // 스프라이트 이미지가 있으면 그걸로 그리고 끝낸다 (없는 동작은 대체 동작으로)
        if (sprites != null && DrawSprite(t, hang))
        {
            g.Restore(saved);
            DrawBubble();
            return;
        }

        // ---- 움직임 ----
        // 걷기 사이클: 560ms에 두 걸음. wphi = 사이클 위상(라디안)
        double wphi = t * 2.0 * Math.PI / 560.0;
        float ph = (float)Math.Sin(wphi);
        float bounce;
        if (dragged || hang || sleeping) bounce = 0f;
        else if (walking) bounce = (1f + (float)Math.Cos(2.0 * wphi)) * 0.5f * 4.5f * s;   // 다리가 교차할 때 가장 높다 (한 걸음에 한 번 출렁)
        else if (playing) bounce = (float)Math.Abs(Math.Sin(t / 140.0)) * 24f * s;
        else bounce = (float)Math.Sin(t / 500.0) * 1.2f * s;
        float lift = dragged ? 12f * s : 0f;

        // ---- 몸 배치 (엉덩이 hipY 기준으로 위아래 쌓는다) ----
        float shoeH = 9f * s, legH = 10f * s;
        float hipY = hang ? BarY + 108f * s : groundY - shoeH - legH - bounce - lift;
        float torsoW = 42f * s, torsoH = 30f * s;
        float torsoTop = hipY - torsoH;
        float headW = 78f * s, headH = 64f * s;
        float droop = sleeping ? 7f * s : 0f;                 // 졸면 머리가 푹 숙여진다
        float headBottom = torsoTop + 6f * s + droop;
        float headTop = headBottom - headH;
        float headCx = cx + face * 2f * s + (walking ? (face * 1.5f + ph) * s : 0f);   // 걸을 땐 머리가 살짝 앞으로 기울고 좌우로 흔들린다
        float headLeft = headCx - headW / 2;
        float faceCx = headCx + face * 5f * s;
        float eyeY = headTop + headH * 0.60f;
        float mouthY = eyeY + 15f * s;

        using (var skinB = new SolidBrush(Skin))
        using (var hairB = new SolidBrush(Hair))
        using (var shirtB = new SolidBrush(Shirt))
        using (var shortsB = new SolidBrush(Shorts))
        using (var shoeB = new SolidBrush(Shoe))
        using (var inkB = new SolidBrush(Ink))
        using (var penLine = new Pen(Ink, 2.5f * s))
        using (var limbO = new Pen(Ink, 9f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var limbI = new Pen(Skin, 5.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var penFace = new Pen(Ink, 2.2f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        using (var penBrow = new Pen(BrowColor, 7.5f * s) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            // 그림자 (점프하면 작아진다)
            if (!hang && !exporting)
                using (var sh = new SolidBrush(Color.FromArgb(46, 0, 0, 0)))
                {
                    float k = Math.Max(0.5f, 1f - (bounce + lift) / (60f * s));
                    Oval(g, sh, cx - 30f * s * k, groundY - 4f * s, 60f * s * k, 8f * s);
                }

            // ---- 팔 (몸통 뒤) ----
            for (int side = -1; side <= 1; side += 2)
            {
                if (eating && side == face) continue;   // 먹는 팔은 얼굴 앞에서 따로 그린다
                float sx = cx + side * 21f * s, sy = torsoTop + 8f * s;
                float hx, hy;
                if (hang) { hx = cx + side * 46f * s - sway; hy = BarY; }
                else if (dragged) { hx = sx + side * 14f * s; hy = sy - 16f * s + (float)Math.Sin(t / 80.0 + side) * 4f * s; }
                else if (playing) { hx = sx + side * 14f * s; hy = sy - 22f * s + (float)Math.Sin(t / 90.0 + side * 1.5) * 4f * s; }
                else if (sleeping) { hx = sx + side * 4f * s; hy = sy + 18f * s; }
                else if (walking)
                {
                    // 팔은 같은 쪽 다리와 반대로 앞뒤로 흔든다
                    double aphase = wphi + (side == 1 ? Math.PI : 0.0);
                    hx = sx + side * 4f * s + face * (float)Math.Sin(aphase) * 4.5f * s;
                    hy = sy + 17f * s - Math.Abs((float)Math.Sin(aphase)) * 2f * s;
                }
                else { hx = sx + side * 5f * s; hy = sy + 17f * s; }
                Limb(limbO, limbI, skinB, penLine, sx, sy, hx, hy, 5f * s);
            }

            // ---- 다리 + 신발 ----
            for (int side = -1; side <= 1; side += 2)
            {
                float lx = cx + side * 10f * s;
                // 걸을 때: 다리가 앞뒤로 엇갈리고(swing), 앞으로 내딛는 동안 발이 들린다(up)
                double sphase = wphi + (side == 1 ? 0.0 : Math.PI);
                float up = walking ? Math.Max(0f, (float)Math.Cos(sphase)) * 5.5f * s : 0f;
                float swing = dangle ? (float)Math.Sin(t / 260.0 + side) * 4f * s
                            : (walking ? face * (float)Math.Sin(sphase) * 7f * s : 0f);
                float legBottom = hipY + legH - up + (dangle ? 6f * s : 0f);
                Limb(limbO, limbI, skinB, penLine, lx, hipY - 4f * s, lx + swing, legBottom + 2f * s, 0);
                float shx = lx + swing + face * 2.5f * s;
                Oval(g, shoeB, shx - 10f * s, legBottom, 20f * s, shoeH);
                g.DrawEllipse(penLine, shx - 10f * s, legBottom, 20f * s, shoeH);
            }

            // ---- 몸통: 티셔츠 + 반바지 ----
            using (var p1 = RoundRect(cx - torsoW / 2, torsoTop, torsoW, torsoH * 0.72f, 8f * s))
            {
                g.FillPath(shirtB, p1);
                g.DrawPath(penLine, p1);
            }
            using (var p2 = RoundRect(cx - torsoW / 2, hipY - 12f * s, torsoW, 12f * s, 4f * s))
            {
                g.FillPath(shortsB, p2);
                g.DrawPath(penLine, p2);
            }
            Oval(g, shoeB, cx - 4f * s, torsoTop + 11f * s, 8f * s, 8f * s);   // 티셔츠 땡땡이

            // ---- 머리 ----
            Oval(g, skinB, headLeft - 4f * s, headTop + headH * 0.5f, 9f * s, 12f * s);          // 귀
            Oval(g, skinB, headLeft + headW - 5f * s, headTop + headH * 0.5f, 9f * s, 12f * s);
            g.DrawEllipse(penLine, headLeft - 4f * s, headTop + headH * 0.5f, 9f * s, 12f * s);
            g.DrawEllipse(penLine, headLeft + headW - 5f * s, headTop + headH * 0.5f, 9f * s, 12f * s);

            // 얼굴형: 턱이 넓은 네모스러운 둥근 얼굴
            using (var facePath = RoundRect(headLeft, headTop, headW, headH, 30f * s))
                g.FillPath(skinB, facePath);

            // 머리카락 (얼굴 모양으로 잘라서 칠한다): 까만 짧은 머리, 이마선은 뾰족뾰족
            using (var headPath = RoundRect(headLeft, headTop, headW, headH, 30f * s))
            using (var bangs = new GraphicsPath())
            using (var penHair = new Pen(HairDark, 1.6f * s))
            {
                float hl = headLeft - 3f * s, hr = headLeft + headW + 3f * s, ht = headTop - 6f * s;
                float line = headTop + headH * 0.30f;
                float seg = (hr - hl) / 8f;
                bangs.AddLine(hl, ht, hr, ht);
                bangs.AddLine(hr, ht, hr, line);
                float prevX = hr, prevY = line;
                for (int i = 1; i <= 8; i++)
                {
                    float px = hr - i * seg, py = line + ((i % 2 == 1) ? 7f * s : 0f);
                    bangs.AddLine(prevX, prevY, px, py);
                    prevX = px; prevY = py;
                }
                bangs.CloseFigure();
                g.SetClip(headPath);
                g.FillPath(hairB, bangs);
                g.DrawPath(penHair, bangs);
                g.ResetClip();
            }
            using (var outline = RoundRect(headLeft, headTop, headW, headH, 30f * s))
                g.DrawPath(penLine, outline);

            // 머리 위 뾰족뾰족한 머리카락 (살짝 흔들린다)
            using (var penSpike = new Pen(HairDark, 1.6f * s) { LineJoin = LineJoin.Round })
                for (int k = -1; k <= 1; k++)
                {
                    float bx = headCx + k * 17f * s + face * 2f * s;
                    float tip = headTop - (k == 0 ? 11f : 8f) * s + (float)Math.Sin(t / 300.0 + k) * 1.5f * s;
                    var spike = new[] {
                        new PointF(bx - 8f * s, headTop + 4f * s),
                        new PointF(bx + k * 2.5f * s, tip),
                        new PointF(bx + 8f * s, headTop + 4f * s) };
                    g.FillPolygon(hairB, spike);
                    g.DrawPolygon(penSpike, spike);
                }

            // ---- 얼굴 ----
            bool blink = (t % 3500) < 120;
            for (int side = -1; side <= 1; side += 2)
            {
                float ex = faceCx + side * 15f * s;

                // 아주 굵고 짧은 눈썹: 평소엔 안쪽이 살짝 내려간 장난꾸러기, 슬프면 팔자, 놀 땐 번쩍
                float slant = sad || hungry ? -3f * s : (playing ? 0f : (sleeping ? 0f : 2f * s));
                float by = eyeY - 11f * s - (playing ? 3f * s : 0f) + (sleeping ? 3f * s : 0f);
                g.DrawLine(penBrow, ex - side * 5.5f * s, by + slant, ex + side * 5.5f * s, by - slant);

                if (sleeping)
                    g.DrawArc(penFace, ex - 6f * s, eyeY - 4f * s, 12f * s, 8f * s, 0, 180);          // 감은 눈 ︶
                else if (playing)
                    g.DrawArc(penFace, ex - 6f * s, eyeY - 3f * s, 12f * s, 9f * s, 180, 180);        // 웃는 눈 ^
                else if (blink)
                    g.DrawLine(penFace, ex - 5f * s, eyeY, ex + 5f * s, eyeY);
                else
                {
                    float px = ex + face * 1.5f * s;
                    Oval(g, inkB, px - 3.3f * s, eyeY - 4.2f * s, 6.6f * s, 8.4f * s);              // 작은 점 눈
                    Oval(g, Brushes.White, px - 2.2f * s, eyeY - 3.1f * s, 2.6f * s, 2.6f * s);    // 반짝
                }
            }

            // 볼터치
            using (var cheek = new SolidBrush(Color.FromArgb(105, 255, 150, 160)))
                for (int side = -1; side <= 1; side += 2)
                    Oval(g, cheek, faceCx + side * 26f * s - 6.5f * s, eyeY + 6f * s, 13f * s, 8f * s);

            // 눈물 (배고프거나 슬플 때)
            if ((hungry || sad) && !sleeping)
                using (var tear = new SolidBrush(Color.FromArgb(190, 150, 205, 250)))
                    Oval(g, tear, faceCx - 19f * s, eyeY + 7f * s + (float)((t / 150) % 3) * s, 4.5f * s, 7f * s);

            // 입
            float mx = faceCx + face * 1f * s;
            if (eating)
            {
                float open = ((t / 170) % 2 == 0 ? 11f : 6f) * s;                                    // 냠냠
                using (var mb = new SolidBrush(MouthIn))
                    Oval(g, mb, mx - 7f * s, mouthY - 2f * s, 14f * s, open);
                g.DrawEllipse(penFace, mx - 7f * s, mouthY - 2f * s, 14f * s, open);
            }
            else if (playing)
            {
                using (var mb = new SolidBrush(MouthIn))
                {
                    g.FillPie(mb, mx - 10f * s, mouthY - 6f * s, 20f * s, 16f * s, 0, 180);          // 활짝 웃음
                    Oval(g, Brushes.White, mx - 7f * s, mouthY - 5f * s, 14f * s, 4f * s);
                }
                g.DrawArc(penFace, mx - 10f * s, mouthY - 6f * s, 20f * s, 16f * s, 0, 180);
            }
            else if (sleeping)
            {
                Oval(g, inkB, mx - 2.5f * s, mouthY, 5f * s, 4f * s);
                float bub = (5f + (float)(Math.Sin(t / 400.0) + 1) * 3.5f) * s;                    // 코 풍선
                using (var bp = new Pen(Color.FromArgb(200, 150, 205, 250), 1.8f * s))
                    g.DrawEllipse(bp, mx + face * 8f * s - bub / 2, mouthY - 5f * s - bub / 2, bub, bub);
            }
            else if (hungry || sad)
            {
                g.DrawArc(penFace, mx - 6f * s, mouthY + 1f * s, 12f * s, 8f * s, 200, 140);          // 시무룩
            }
            else
            {
                // 씩 웃는 큰 미소
                g.DrawArc(penFace, mx - 13f * s, mouthY - 8f * s, 26f * s, 14f * s, 10, 160);
            }

            // ---- 먹는 팔 + 주먹밥 (얼굴 앞) ----
            if (eating)
            {
                float bob = (float)Math.Sin(t / 170.0) * 2f * s;
                float sx = cx + face * 21f * s, sy = torsoTop + 8f * s;
                float hx = faceCx + face * 15f * s, hy = mouthY + 5f * s + bob;
                Limb(limbO, limbI, skinB, penLine, sx, sy, hx, hy, 5f * s);
                using (var rice = new GraphicsPath())
                {
                    rice.AddPolygon(new[] {
                        new PointF(hx, hy - 17f * s), new PointF(hx - 11f * s, hy - 1f * s), new PointF(hx + 11f * s, hy - 1f * s) });
                    g.FillPath(Brushes.White, rice);
                    g.DrawPath(penLine, rice);
                }
                using (var nori = new SolidBrush(Color.FromArgb(120, 140, 130)))
                    g.FillRectangle(nori, hx - 7f * s, hy - 7f * s, 14f * s, 6f * s);
                Oval(g, skinB, hx - 5f * s, hy - 2f * s, 10f * s, 10f * s);
                g.DrawEllipse(penLine, hx - 5f * s, hy - 2f * s, 10f * s, 10f * s);
            }

            // ---- 놀 때 반짝이 ----
            if (playing)
                using (var star = new SolidBrush(Color.FromArgb(255, 231, 120)))
                    for (int i = 0; i < 3; i++)
                    {
                        double a = t / 260.0 + i * 2.1;
                        float qx = headCx + (float)Math.Cos(a) * 52f * s, qy = headTop + 24f * s + (float)Math.Sin(a) * 14f * s;
                        float r = (4f + (float)Math.Sin(t / 120.0 + i) * 1.5f) * s;
                        g.FillPolygon(star, new[] {
                            new PointF(qx, qy - r * 1.6f), new PointF(qx + r * 0.5f, qy - r * 0.5f), new PointF(qx + r * 1.6f, qy),
                            new PointF(qx + r * 0.5f, qy + r * 0.5f), new PointF(qx, qy + r * 1.6f), new PointF(qx - r * 0.5f, qy + r * 0.5f),
                            new PointF(qx - r * 1.6f, qy), new PointF(qx - r * 0.5f, qy - r * 0.5f) });
                    }

            // ---- 자는 중 Zz ----
            if (sleeping)
            {
                float zy = (float)Math.Sin(t / 400.0) * 3f * s;
                g.DrawString("Z", font, inkB, headCx + 36f * s, headTop - 4f * s + zy);
                g.DrawString("z", font, inkB, headCx + 48f * s, headTop - 14f * s - zy);
            }
        }

        g.Restore(saved);   // 말풍선은 회전/흔들림 없이 그린다

        DrawBubble();
    }

    void DrawBubble()
    {
        if (pet.Speech == null) return;
        bool th = pet.Thought;
        Font bf = th ? thoughtFont : bubbleFont;
        float maxW = W - 30 * S;
        var sz = g.MeasureString(pet.Speech, bf, (int)maxW);
        float bw = Math.Max(sz.Width + 20 * S, 46 * S), bh = sz.Height + 14 * S;
        float bx = (W - bw) / 2, by = 4 * S, r = 13 * S;
        Color fill = th ? Color.FromArgb(238, 246, 255) : Color.FromArgb(255, 251, 238);
        Color line = th ? Color.FromArgb(140, 175, 225) : Color.FromArgb(255, 150, 110);
        Color ink = th ? Color.FromArgb(60, 85, 130) : Color.FromArgb(80, 50, 35);
        using (var sh = RoundRect(bx + 1.5f * S, by + 2.5f * S, bw, bh, r))
        using (var sb = new SolidBrush(Color.FromArgb(45, 0, 0, 0))) g.FillPath(sb, sh);
        float cx = W / 2f;
        using (var path = RoundRect(bx, by, bw, bh, r))
        using (var fb = new SolidBrush(fill))
        using (var pen = new Pen(line, 2f * S) { LineJoin = LineJoin.Round })
        {
            g.FillPath(fb, path);
            g.DrawPath(pen, path);
            if (!th)
            {
                var tri = new PointF[] { new PointF(cx - 6 * S, by + bh - 1f), new PointF(cx + 6 * S, by + bh - 1f), new PointF(cx, by + bh + 10 * S) };
                g.FillPolygon(fb, tri);
                g.DrawLine(pen, tri[0], tri[2]);
                g.DrawLine(pen, tri[2], tri[1]);
                using (var cover = new Pen(fill, 2.6f * S)) g.DrawLine(cover, cx - 5 * S, by + bh, cx + 5 * S, by + bh);
            }
            else
            {
                g.FillEllipse(fb, cx - 4.5f * S, by + bh + 3 * S, 9 * S, 9 * S);
                g.DrawEllipse(pen, cx - 4.5f * S, by + bh + 3 * S, 9 * S, 9 * S);
                g.FillEllipse(fb, cx + 2 * S, by + bh + 13 * S, 5 * S, 5 * S);
                g.DrawEllipse(pen, cx + 2 * S, by + bh + 13 * S, 5 * S, 5 * S);
            }
        }
        using (var fmt = new StringFormat { Alignment = StringAlignment.Center })
        using (var ib = new SolidBrush(ink))
            g.DrawString(pet.Speech, bf, ib, new RectangleF(bx + 10 * S, by + 7 * S, bw - 20 * S, sz.Height + 2 * S), fmt);
    }

    static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
    {
        var p = new GraphicsPath();
        p.AddArc(x, y, 2 * r, 2 * r, 180, 90);
        p.AddArc(x + w - 2 * r, y, 2 * r, 2 * r, 270, 90);
        p.AddArc(x + w - 2 * r, y + h - 2 * r, 2 * r, 2 * r, 0, 90);
        p.AddArc(x, y + h - 2 * r, 2 * r, 2 * r, 90, 90);
        p.CloseFigure();
        return p;
    }
}

static class Program
{
    public static void LogInfo(string msg)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".desk-pet");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "trace.log"), DateTime.Now.ToString("HH:mm:ss.fff") + " " + msg + "\r\n");
        }
        catch { }
    }

    static void LogError(Exception ex)
    {
        try
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".desk-pet");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"),
                DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + (ex == null ? "(null)" : ex.ToString()) + "\r\n\r\n");
        }
        catch { }
    }

    [STAThread]
    static void Main(string[] args)
    {
        // 미리보기 모드: DeskPet.exe --preview out.png  (창 없이 자세 모음 이미지만 저장하고 끝낸다)
        if (args.Length == 2 && args[0] == "--preview")
        {
            PetForm.SetProcessDPIAware();
            using (var f = new PetForm(new Pet())) f.RenderSheet(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--export-sprites")
        {
            PetForm.SetProcessDPIAware();
            using (var f = new PetForm(new Pet())) f.ExportSprites(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--preview-chat")
        {
            PetForm.SetProcessDPIAware();
            new ChatForm(new Pet()).Snapshot(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--test-chat")
        {
            PetForm.SetProcessDPIAware();
            var cf = new ChatForm(new Pet());
            var tm = new System.Windows.Forms.Timer(); tm.Interval = 800; int stage = 0;
            tm.Tick += delegate
            {
                if (stage == 0) { SendKeys.SendWait("abc"); stage = 1; }
                else { cf.Snapshot2(args[1]); tm.Stop(); Application.Exit(); }
            };
            cf.Shown += delegate { tm.Start(); };
            Application.Run(cf);
            return;
        }
        if (args.Length == 2 && args[0] == "--preview-bubble")
        {
            PetForm.SetProcessDPIAware();
            using (var f = new PetForm(new Pet())) f.RenderBubbles(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--preview-setup")
        {
            PetForm.SetProcessDPIAware();
            ChatForm.ShowKeySetup(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--preview-profile")
        {
            PetForm.SetProcessDPIAware();
            ChatForm.EnsureProfile(true, args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "--preview-walk")
        {
            PetForm.SetProcessDPIAware();
            using (var f = new PetForm(new Pet())) f.RenderWalk(args[1]);
            return;
        }
        bool created;
        using (var mutex = new Mutex(true, "DeskPet.SingleInstance", out created))
        {
            if (!created) return;
            // 예상 못한 예외로 펫이 죽거나 멈추지 않게: 로그만 남기고 계속 실행
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object s, ThreadExceptionEventArgs ev) { LogError(ev.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs ev) { LogError(ev.ExceptionObject as Exception); };
            PetForm.SetProcessDPIAware();
            Application.EnableVisualStyles();
            var pet = Pet.Load();
            Application.Run(new PetForm(pet));
        }
    }
}

