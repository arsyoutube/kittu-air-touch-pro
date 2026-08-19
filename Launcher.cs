using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;

namespace AirTouch
{
    class Program
    {
        static void Main(string[] args)
        {
            Console.Title = "AirTouch Remote - Keyboard & Mouse Controller";
            Console.ForegroundColor = ConsoleColor.Cyan;

            string appDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AirTouchRemote");
            if (!Directory.Exists(appDir))
            {
                Directory.CreateDirectory(appDir);
            }

            Console.WriteLine("===============================================================");
            Console.WriteLine("        ⚡ AIRTOUCH - SINGLE STANDALONE EXECUTABLE            ");
            Console.WriteLine("===============================================================");
            Console.WriteLine(" [*] Initializing embedded components...");

            // Extract embedded bundle if exists or copy local files
            string currentDir = AppDomain.CurrentDomain.BaseDirectory;
            string bundleZip = Path.Combine(currentDir, "bundle.zip");

            if (File.Exists(bundleZip))
            {
                try
                {
                    using (ZipArchive archive = ZipFile.OpenRead(bundleZip))
                    {
                        foreach (ZipArchiveEntry entry in archive.Entries)
                        {
                            string destinationPath = Path.Combine(appDir, entry.FullName);
                            string dir = Path.GetDirectoryName(destinationPath);
                            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                            {
                                Directory.CreateDirectory(dir);
                            }
                            if (!string.IsNullOrEmpty(entry.Name))
                            {
                                entry.ExtractToFile(destinationPath, true);
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine("Extract error: " + ex.Message);
                }
            }
            else
            {
                // Copy current files to appDir if running in dev
                CopyDirectory(currentDir, appDir);
            }

            // Find Node.js
            string nodePath = "node";
            string defaultNode = @"C:\Program Files\nodejs\node.exe";
            if (File.Exists(defaultNode))
            {
                nodePath = defaultNode;
            }

            string serverScript = Path.Combine(appDir, "server.js");
            if (!File.Exists(serverScript))
            {
                serverScript = Path.Combine(currentDir, "server.js");
            }

            Console.WriteLine(" [*] Launching Remote Controller Engine...");
            Console.WriteLine("===============================================================\n");

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo
                {
                    FileName = nodePath,
                    Arguments = "\"" + serverScript + "\"",
                    WorkingDirectory = File.Exists(Path.Combine(appDir, "server.js")) ? appDir : currentDir,
                    UseShellExecute = false,
                    RedirectStandardInput = false,
                    RedirectStandardOutput = false,
                    RedirectStandardError = false
                };

                Process serverProcess = Process.Start(psi);
                serverProcess.WaitForExit();
            }
            catch (Exception ex)
            {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine("\n[ERROR] Could not start Node.js server: " + ex.Message);
                Console.WriteLine("Please ensure Node.js is installed from https://nodejs.org/");
                Console.ForegroundColor = ConsoleColor.Gray;
                Console.WriteLine("\nPress any key to exit...");
                Console.ReadKey();
            }
        }

        static void CopyDirectory(string sourceDir, string targetDir)
        {
            Directory.CreateDirectory(targetDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                string name = Path.GetFileName(file);
                if (name.EndsWith(".exe") && name.StartsWith("AirTouch")) continue;
                string dest = Path.Combine(targetDir, name);
                try { File.Copy(file, dest, true); } catch { }
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                string name = Path.GetFileName(dir);
                if (name == "dist" || name == ".git") continue;
                string dest = Path.Combine(targetDir, name);
                try { CopyDirectory(dir, dest); } catch { }
            }
        }
    }
}
