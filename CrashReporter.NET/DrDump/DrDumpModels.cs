using System;

namespace CrashReporterDotNET.com.drdump
{
    public class ClientLib
    {
        public ushort V1 { get; set; }
        public ushort V2 { get; set; }
        public ushort V3 { get; set; }
        public ushort V4 { get; set; }
    }

    public class Application
    {
        public string ApplicationGUID { get; set; }
        public string AppName { get; set; }
        public string CompanyName { get; set; }
        public string Email { get; set; }
        public ushort V1 { get; set; }
        public ushort V2 { get; set; }
        public ushort V3 { get; set; }
        public ushort V4 { get; set; }
        public string MainModule { get; set; }
    }

    public class ExceptionInfo
    {
        public int HResult { get; set; }
        public ExceptionInfo InnerException { get; set; }
        public string Message { get; set; }
        public string Source { get; set; }
        public string StackTrace { get; set; }
        public string Type { get; set; }
    }

    public class ExceptionDescription
    {
        public string ClrVersion { get; set; }
        public DateTime CrashDate { get; set; }
        public ExceptionInfo Exception { get; set; }
        public string ExceptionString { get; set; }
        public string OS { get; set; }
        public int PCID { get; set; }
    }

    public class DetailedExceptionDescription
    {
        public string DeveloperMessage { get; set; }
        public ExceptionDescription Exception { get; set; }
        public byte[] PngScreenShot { get; set; }
        public string UserDescription { get; set; }
        public string UserEmail { get; set; }
    }

    public class Response
    {
        public string ClientID { get; set; }
        public byte[] Context { get; set; }
        public int DumpGroupID { get; set; }
        public bool DumpGroupIDSpecified { get; set; }
        public int DumpID { get; set; }
        public bool DumpIDSpecified { get; set; }
        public byte[] Garbage { get; set; }
        public int ProblemID { get; set; }
        public bool ProblemIDSpecified { get; set; }
        public string UrlToProblem { get; set; }
    }

    public class StopResponse : Response { }
    public class NeedReportResponse : Response { }

    public class ErrorResponse : Response
    {
        public string Error { get; set; }
    }
}
