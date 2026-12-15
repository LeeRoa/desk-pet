// DeskPet 설치 프로그램 (payload.zip 을 리소스로 내장). 설치: 실행만 하면 됨 / 제거: Setup.exe /uninstall
using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Windows.Forms;
using Microsoft.Win32;

static class Setup
{
    const string AppName = "DeskPet";
    const string UninstKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\DeskPet";
    static string InstallDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeskPet"); } }
    static string DesktopLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "DeskPet.lnk"); } }
    static string StartLnk { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "DeskPet.lnk"); } }

    [STAThread]
    static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && args[0].ToLower() == "/uninstall") return Uninstall();
            return Install();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            return 1;
        }
    }

    static void KillRunning()
    {
        foreach (var p in Process.GetProcessesByName("DeskPet"))
        {
            try
            {
                if (p.MainModule.FileName.StartsWith(InstallDir, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(3000); }
            }
            catch { }
        }
    }

    static void MakeLink(string lnk, string target)
    {
        Type t = Type.GetTypeFromProgID("WScript.Shell");
        object sh = Activator.CreateInstance(t);
        object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, sh, new object[] { lnk });
        Type st = sc.GetType();
        st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { target });
        st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
        st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
    }

    static int Install()
    {
        string dir = InstallDir;
        bool existed = Directory.Exists(dir);
        if (MessageBox.Show((existed ? "DeskPet 을(를) 업데이트할까요?" : "DeskPet 을(를) 설치할까요?") + "\n\n설치 위치: " + dir,
            AppName + " 설치", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 0;

        KillRunning();
        Directory.CreateDirectory(dir);
        string tmp = Path.Combine(Path.GetTempPath(), "deskpet_payload.zip");
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("payload.zip"))
        using (FileStream f = File.Create(tmp)) s.CopyTo(f);
        // 덮어쓰기 추출
        using (ZipArchive z = ZipFile.OpenRead(tmp))
        {
            foreach (ZipArchiveEntry e in z.Entries)
            {
                string dest = Path.GetFullPath(Path.Combine(dir, e.FullName.Replace('/', Path.DirectorySeparatorChar)));
                if (!dest.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) continue;
                if (e.Name.Length == 0) { Directory.CreateDirectory(dest); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                e.ExtractToFile(dest, true);
            }
        }
        File.Delete(tmp);

        string setupCopy = Path.Combine(dir, "Setup.exe");
        try { File.Copy(Application.ExecutablePath, setupCopy, true); } catch { }

        string exe = Path.Combine(dir, "DeskPet.exe");
        MakeLink(DesktopLnk, exe);
        MakeLink(StartLnk, exe);

        using (RegistryKey k = Registry.CurrentUser.CreateSubKey(UninstKey))
        {
            k.SetValue("DisplayName", "DeskPet");
            k.SetValue("DisplayVersion", FileVersionOrEmpty());
            k.SetValue("InstallLocation", dir);
            k.SetValue("DisplayIcon", exe);
            k.SetValue("UninstallString", "\"" + setupCopy + "\" /uninstall");
            k.SetValue("NoModify", 1);
            k.SetValue("NoRepair", 1);
        }

        Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = dir });
        MessageBox.Show("설치가 끝났어요! 바탕화면 / 시작 메뉴의 DeskPet 으로 다시 실행할 수 있어요.", AppName);
        return 0;
    }

    static string FileVersionOrEmpty()
    {
        try { return Assembly.GetExecutingAssembly().GetManifestResourceStream("version.txt") == null ? "" : new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("version.txt")).ReadToEnd().Trim(); }
        catch { return ""; }
    }

    static int Uninstall()
    {
        if (MessageBox.Show("DeskPet 을(를) 제거할까요?\n(설정/펫 상태는 %USERPROFILE%\\.desk-pet 에 그대로 남습니다)",
            AppName + " 제거", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return 0;
        KillRunning();
        try { File.Delete(DesktopLnk); } catch { }
        try { File.Delete(StartLnk); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(UninstKey, false); } catch { }
        // 실행 중인 Setup.exe 자신은 지울 수 없으므로 종료 후 cmd 로 폴더 삭제
        string dir = InstallDir;
        var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 3 127.0.0.1 >nul & rmdir /s /q \"" + dir + "\"");
        psi.CreateNoWindow = true; psi.UseShellExecute = false;
        Process.Start(psi);
        return 0;
    }
}
