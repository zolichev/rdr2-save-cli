using System.Diagnostics;

using System.Security.Cryptography;
using Slot;

sealed class Codec : IDisposable
{
    readonly DirectoryInfo temp = Directory.CreateTempSubdirectory("rdr2-");
    static string Tool => Path.GetFullPath(Environment.GetEnvironmentVariable("RDR2_CODEC") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Rdr2SaveCli","UniversalSaveEditor.exe"));
    FileStream? verified;
    string FileAt(string name) => Path.Combine(temp.FullName, name);
    const string Expected = "936CA77C1E32830F000347401F61B934B749F041F79164916E1215AEB04CD6F1";
    public static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    void Invoke(params string[] args)
    {
        if (verified == null)
        {
            if(!File.Exists(Tool)) throw new FileNotFoundException("Install Universal Save Editor with install-codec.ps1 or set RDR2_CODEC."); verified = File.OpenRead(Tool);
            if (Convert.ToHexString(SHA256.HashData(verified)) != Expected)
                throw new InvalidDataException("Codec SHA-256 mismatch.");
        }
        var start = new ProcessStartInfo(Tool)
        {
            WorkingDirectory = temp.FullName, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in args) start.ArgumentList.Add(a);
        using var child = Process.Start(start) ?? throw new IOException("Cannot start codec.");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(30000))
        {
            child.Kill(true);
            child.WaitForExit();
            throw new IOException("Codec timed out.");
        }
        Task.WaitAll(stdout, stderr);
        if (child.ExitCode != 0)
            throw new InvalidDataException($"Codec {args[0]} failed: {stderr.Result.Trim()} {stdout.Result.Trim()}");
    }

    public SaveFile Read(byte[] input)
    {
        CheckHeader(input);
        File.WriteAllBytes(FileAt("SRDR30000"), input);
        File.Delete(FileAt("raw"));
        Invoke("decode", "SRDR30000", "-o", "raw");
        var data = File.ReadAllBytes(FileAt("raw"));
        if (data.Length != input.Length || !data.AsSpan(272, 8).SequenceEqual("RSAV\x03\0\0\0"u8))
            throw new InvalidDataException("Unsupported save. Expected PC Story Mode RSAV v3.");
        var s = new SaveFile(data[..SaveFile.HeaderSize], data[SaveFile.HeaderSize..]);
        var bad = s.BadChecksums();
        if (bad.Count > 0) throw new InvalidDataException("Bad checksums: " + string.Join(", ", bad));
        return s;
    }

    public static void CheckHeader(byte[] input)
    {
        if (input.Length is < 512 or > 16777216 || input.Length % 16 != 0 ||
            !input.AsSpan(0, 4).SequenceEqual(new byte[] {0, 0, 0, 4}))
            throw new InvalidDataException("Expected a PC story save with header 00000004.");
    }

    public byte[] Encode(byte[] source, SaveFile edited)
    {
        edited.UpdateChecksums();
        File.WriteAllBytes(FileAt("SRDR30000"), source);
        File.WriteAllBytes(FileAt("edited"), [..edited.Header, ..edited.Body]);
        File.Delete(FileAt("SRDR30001"));
        Invoke("encode", "SRDR30000", "edited", "-o", "SRDR30001");
        var output = File.ReadAllBytes(FileAt("SRDR30001"));
        var actual = Read(output);
        if (!actual.Body.AsSpan().SequenceEqual(edited.Body) || !actual.Header.AsSpan().SequenceEqual(edited.Header))
            throw new InvalidDataException("Decoded result differs from the intended data.");
        return output;
    }

    public void Dispose()
    {
        verified?.Dispose();
        // Cleanup must not report a committed write as failed.
        for (int attempt = 0; attempt < 10; attempt++)
        {
            try
            {
                temp.Delete(true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (attempt == 9) Console.Error.WriteLine(Json.Text(new { warning = ex.Message, directory = temp.FullName }));
                else Thread.Sleep(100 + attempt * 50);
            }
        }
    }
}
