using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

using Corathing.Contracts.Services;

namespace Corathing.Contracts.Utils.Secrets;

/// <summary>
/// Windows DPAPI(현재 사용자 범위)로 비밀 값을 감싼다. 같은 PC 의 같은 Windows 사용자만 풀 수 있다.
/// 상태 파일을 다른 PC 로 옮기면 비밀 값은 풀리지 않아 비워지고, 다시 입력해야 한다.
/// 추가 패키지(System.Security.Cryptography.ProtectedData) 대신 crypt32 를 직접 부른다 (배경: 백서 D-29).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretService : ISecretService
{
    /// <summary>
    /// 이 서비스가 쓰는 머리. 뒤에 DPAPI 결과의 base64 가 붙는다.
    /// </summary>
    public const string Scheme = SecretOptions.Prefix + "dpapi:v1:";

    // 같은 사용자의 다른 프로그램이 DPAPI 로 감싼 값과 섞이지 않게 하는 고정 엔트로피. 바꾸면 기존 값을 못 푼다.
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Corathing.Secrets.v1");

    private const int CRYPTPROTECT_UI_FORBIDDEN = 0x1;

    public string Protect(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (SecretOptions.IsProtected(value))
            return value;

        var plain = Encoding.UTF8.GetBytes(value);
        try
        {
            return Scheme + Convert.ToBase64String(Crypt(plain, protect: true));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
        }
    }

    public string? Unprotect(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!SecretOptions.IsProtected(value))
            return value;
        if (!value.StartsWith(Scheme, StringComparison.Ordinal))
            return null; // 모르는 방식(다음 버전 등)

        try
        {
            var plain = Crypt(Convert.FromBase64String(value[Scheme.Length..]), protect: false);
            try
            {
                return Encoding.UTF8.GetString(plain);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plain);
            }
        }
        catch (FormatException)
        {
            return null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    private static byte[] Crypt(byte[] data, bool protect)
    {
        var input = Allocate(data);
        var entropy = Allocate(Entropy);
        var output = default(DataBlob);
        try
        {
            var ok = protect
                ? CryptProtectData(ref input, null, ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output)
                : CryptUnprotectData(ref input, IntPtr.Zero, ref entropy, IntPtr.Zero, IntPtr.Zero, CRYPTPROTECT_UI_FORBIDDEN, out output);
            if (!ok)
                throw new CryptographicException(Marshal.GetLastPInvokeError());

            var result = new byte[output.cbData];
            if (output.cbData > 0)
                Marshal.Copy(output.pbData, result, 0, output.cbData);
            return result;
        }
        finally
        {
            Free(ref input);
            Free(ref entropy);
            if (output.pbData != IntPtr.Zero)
            {
                ZeroUnmanaged(output.pbData, output.cbData);
                LocalFree(output.pbData);
            }
        }
    }

    private static DataBlob Allocate(byte[] data)
    {
        var blob = new DataBlob { cbData = data.Length, pbData = Marshal.AllocHGlobal(Math.Max(data.Length, 1)) };
        Marshal.Copy(data, 0, blob.pbData, data.Length);
        return blob;
    }

    private static void Free(ref DataBlob blob)
    {
        if (blob.pbData == IntPtr.Zero)
            return;
        ZeroUnmanaged(blob.pbData, blob.cbData);
        Marshal.FreeHGlobal(blob.pbData);
        blob.pbData = IntPtr.Zero;
    }

    private static void ZeroUnmanaged(IntPtr pointer, int length)
    {
        for (int i = 0; i < length; i++)
            Marshal.WriteByte(pointer, i, 0);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(
        ref DataBlob pDataIn, string? szDataDescr, ref DataBlob pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(
        ref DataBlob pDataIn, IntPtr ppszDataDescr, ref DataBlob pOptionalEntropy,
        IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DataBlob pDataOut);

    [DllImport("kernel32.dll")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
