using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace NWOPC
{
    public static class AppVersionInfo
    {
        private static readonly Version _version = typeof(AppVersionInfo).Assembly.GetName().Version;

        public static Version Version
        {
            get { return _version; }
        }

        public static string VersionString
        {
            get { return _version.Major + "." + _version.Minor + "." + _version.Build; }
        }

        public static int Major
        {
            get { return _version.Major; }
        }

        public static int Minor
        {
            get { return _version.Minor; }
        }

        public static int Build
        {
            get { return _version.Build; }
        }

        public static Icon LoadAppIcon()
        {
            try
            {
                Assembly asm = typeof(AppVersionInfo).Assembly;
                using (Stream stream = asm.GetManifestResourceStream("NWOPC.picture.app.ico"))
                {
                    if (stream != null)
                    {
                        return new Icon(stream);
                    }
                }
            }
            catch
            {
                // Fallback ke icon default sistem jika gagal
            }

            return SystemIcons.Application;
        }

        public static Image LoadAppLogoImage()
        {
            try
            {
                Assembly asm = typeof(AppVersionInfo).Assembly;
                using (Stream stream = asm.GetManifestResourceStream("NWOPC.picture.logo.png"))
                {
                    if (stream != null)
                    {
                        using (Image img = Image.FromStream(stream))
                        {
                            return new Bitmap(img);
                        }
                    }
                }
            }
            catch
            {
                // Abaikan jika gagal memuat gambar
            }

            return null;
        }
    }
}
