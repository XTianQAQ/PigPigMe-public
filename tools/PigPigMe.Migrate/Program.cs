using PigPigMe.Portable;
if(args.Length is not (4 or 6)) throw new ArgumentException("Expected: applicationData todoFolder images destination");
UserData.Export(args[0],args[1],args[2],args[3]);
if (args.Length == 6) {
    try { UserData.EncryptArchive(args[3], args[4], args[5]); }
    finally { File.Delete(args[3]); }
    Console.WriteLine("已导出加密包：" + args[4]);
    Console.WriteLine("恢复密钥仅保存在本机：" + args[5]);
} else Console.WriteLine("已导出：" + args[3]);
