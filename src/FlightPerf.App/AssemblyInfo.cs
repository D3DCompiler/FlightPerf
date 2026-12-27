using System.Reflection;
using System.Runtime.InteropServices;

// 经典(非 SDK)csproj 不会自动生成程序集信息,
// 这些特性同时决定 Win32 版本资源块 —— 它出现在文件属性、
// UAC / SmartScreen 对话框以及任务管理器的程序名与发布者栏中。
[assembly: AssemblyTitle("FlightPerf 起降性能计算")]
[assembly: AssemblyDescription("面向飞行模拟的主流民航机型起飞 / 降落 / 燃油航程性能计算")]
[assembly: AssemblyConfiguration("Release")]
[assembly: AssemblyCompany("FlightPerf")]
[assembly: AssemblyProduct("FlightPerf")]
[assembly: AssemblyCopyright("仅供飞行模拟使用,不得作为真实飞行运行依据")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]

[assembly: ComVisible(false)]
[assembly: Guid("7E3A1B10-0002-4A01-9C01-0A1B2C3D4E02")]

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]
