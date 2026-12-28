// GeZi —— 多网盘下载器 (Multi-cloud downloader)

using System;
using System.Runtime.InteropServices;
using System.Text;
using GeZi.Core.Accounts;

namespace GeZi.Services.Accounts
{
    /// <summary>Windows 凭据管理器保险箱（CredReadW / CredWriteW / CredDeleteW）。</summary>
    public sealed class WindowsCredentialVault : ISecretVault
    {
        private const int CRED_TYPE_GENERIC = 1;
        private const int CRED_PERSIST_LOCAL_MACHINE = 2;

        /// <summary>系统上限 5*512 = 2560 字节；留 160 字节余量给其它字段。</summary>
        private const int MaxBlobBytes = 2400;

        /// <summary>TargetName 的字符上限（CRED_MAX_STRING_LENGTH）。</summary>
        private const int MaxTargetChars = 240;

        public string Name
        {
            get { return "windows-credential"; }
        }

        public bool TryGet(string reference, out string secret)
        {
            secret = null;
            if (!IsUsableTarget(reference))
                return false;

            IntPtr ptr = IntPtr.Zero;
            try
            {
                if (!CredReadW(reference, CRED_TYPE_GENERIC, 0, out ptr) || ptr == IntPtr.Zero)
                    return false;

                var cred = (CREDENTIAL)Marshal.PtrToStructure(ptr, typeof(CREDENTIAL));
                if (cred.CredentialBlobSize <= 0 || cred.CredentialBlob == IntPtr.Zero)
                    return false;

                byte[] blob = new byte[cred.CredentialBlobSize];
                Marshal.Copy(cred.CredentialBlob, blob, 0, blob.Length);
                secret = Encoding.Unicode.GetString(blob);
                return !string.IsNullOrEmpty(secret);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (ptr != IntPtr.Zero)
                    CredFree(ptr);
            }
        }

        public bool Set(string reference, string secret)
        {
            if (!IsUsableTarget(reference) || string.IsNullOrEmpty(secret))
                return false;

            byte[] blob = Encoding.Unicode.GetBytes(secret);
            if (blob.Length > MaxBlobBytes)
                return false;   // 这条放不下：由链式保险箱落到 DPAPI

            IntPtr blobPtr = IntPtr.Zero;
            IntPtr targetPtr = IntPtr.Zero;
            IntPtr userPtr = IntPtr.Zero;
            try
            {
                blobPtr = Marshal.AllocHGlobal(blob.Length);
                targetPtr = Marshal.StringToCoTaskMemUni(reference);
                userPtr = Marshal.StringToCoTaskMemUni("GeZi");
                Marshal.Copy(blob, 0, blobPtr, blob.Length);

                var cred = new CREDENTIAL
                {
                    Type = CRED_TYPE_GENERIC,
                    TargetName = targetPtr,
                    CredentialBlobSize = blob.Length,
                    CredentialBlob = blobPtr,
                    Persist = CRED_PERSIST_LOCAL_MACHINE,
                    UserName = userPtr,
                };

                return CredWriteW(ref cred, 0);
            }
            catch
            {
                return false;
            }
            finally
            {
                if (blobPtr != IntPtr.Zero) Marshal.FreeHGlobal(blobPtr);
                if (targetPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(targetPtr);
                if (userPtr != IntPtr.Zero) Marshal.FreeCoTaskMem(userPtr);
            }
        }

        public void Delete(string reference)
        {
            if (!IsUsableTarget(reference))
                return;

            try { CredDeleteW(reference, CRED_TYPE_GENERIC, 0); }
            catch
            {
                // 本来就不存在 / 系统服务不可用：忽略，链式保险箱还会删 DPAPI 那份。
            }
        }

        private static bool IsUsableTarget(string reference)
        {
            return !string.IsNullOrEmpty(reference) && reference.Length <= MaxTargetChars;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct CREDENTIAL
        {
            public int Flags;
            public int Type;
            public IntPtr TargetName;
            public IntPtr Comment;
            public System.Runtime.InteropServices.ComTypes.FILETIME LastWritten;
            public int CredentialBlobSize;
            public IntPtr CredentialBlob;
            public int Persist;
            public int AttributeCount;
            public IntPtr Attributes;
            public IntPtr TargetAlias;
            public IntPtr UserName;
        }

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredReadW(string targetName, int type, int flags, out IntPtr credential);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredWriteW(ref CREDENTIAL credential, int flags);

        [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern bool CredDeleteW(string targetName, int type, int flags);

        [DllImport("advapi32.dll", SetLastError = true, ExactSpelling = true)]
        private static extern bool CredFree(IntPtr buffer);
    }
}
