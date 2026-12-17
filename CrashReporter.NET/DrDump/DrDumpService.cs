using System;
using System.ComponentModel;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using CrashReporterDotNET.com.drdump;

namespace CrashReporterDotNET.DrDump
{
    internal class DrDumpService
    {
        public delegate void SendRequestCompletedEventHandler(object sender, SendRequestCompletedEventArgs args);
        public event SendRequestCompletedEventHandler SendRequestCompleted;

        private SendRequestState _sendRequestState;
        private readonly HttpClient _httpClient;
        private Uri _serviceUri = new Uri("https://drdump.com/Service/CrashReporterReportUploader.svc");

        private static readonly XNamespace Ns = "https://www.drdump.com/services";
        private static readonly XNamespace Soap = "http://www.w3.org/2003/05/soap-envelope";
        private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

        public DrDumpService(IWebProxy webProxy = null)
        {
            var handler = new HttpClientHandler { Proxy = webProxy, UseProxy = webProxy != null };
            _httpClient = new HttpClient(handler);

            var overrideUrl = Microsoft.Win32.Registry.GetValue(
                @"HKEY_LOCAL_MACHINE\SOFTWARE\Idol Software\DumpUploader", "ServiceURL", null) as string;
            if (!string.IsNullOrEmpty(overrideUrl) && Uri.TryCreate(overrideUrl, UriKind.Absolute, out var uri))
                _serviceUri = new UriBuilder(_serviceUri) { Scheme = uri.Scheme, Host = uri.Host, Port = uri.Port }.Uri;
        }

        public void SendAnonymousReportAsync(Exception exception, string toEmail, Guid? applicationId)
        {
            _sendRequestState = new SendRequestState
            {
                AnonymousData = new AnonymousData { Exception = exception, ToEmail = toEmail, ApplicationID = applicationId }
            };
            _ = SendAnonymousReportAsyncCore();
        }

        private async Task SendAnonymousReportAsyncCore()
        {
            var state = _sendRequestState;
            try
            {
                var response = await SendAnonymousReportAsync(SendRequestState.GetClientLib(),
                    state.GetApplication(), state.GetExceptionDescription(true)).ConfigureAwait(false);
                state.SendAnonymousReportResult = new SendAnonymousReportCompletedEventArgs(response, null, false, state);

                if (state.PrivateData != null)
                    await SendAdditionalDataAsyncCore(null, state).ConfigureAwait(false);
                else
                {
                    if (response is ErrorResponse error) throw new Exception(error.Error);
                    SendRequestCompleted?.Invoke(this, new SendRequestCompletedEventArgs(response, null, false));
                }
            }
            catch (Exception ex)
            {
                SendRequestCompleted?.Invoke(this, new SendRequestCompletedEventArgs(null, ex, false));
            }
        }

        public string SendReportSilently(Exception exception, string toEmail, Guid? applicationId, string developerMessage,
            string from, string userMessage, byte[] screenshot)
        {
            _sendRequestState = new SendRequestState
            {
                AnonymousData = new AnonymousData { Exception = exception, ToEmail = toEmail, ApplicationID = applicationId },
                PrivateData = new PrivateData { UserEmail = from, UserMessage = userMessage, DeveloperMessage = developerMessage, Screenshot = screenshot }
            };

            var response = SendAnonymousReport(SendRequestState.GetClientLib(), _sendRequestState.GetApplication(),
                _sendRequestState.GetExceptionDescription(true));
            if (response is ErrorResponse error) throw new Exception(error.Error);

            if (response is NeedReportResponse)
            {
                var additional = SendAdditionalData(response.Context, _sendRequestState.GetDetailedExceptionDescription());
                if (additional is ErrorResponse additionalError) throw new Exception(additionalError.Error);
                return additional.UrlToProblem;
            }
            return response.UrlToProblem;
        }

        public void SendAdditionalDataAsync(Control control, string developerMessage, string userEmail,
            string userMessage, byte[] screenshot)
        {
            lock (_sendRequestState)
            {
                _sendRequestState.PrivateData = new PrivateData
                {
                    UserEmail = userEmail,
                    UserMessage = userMessage,
                    DeveloperMessage = developerMessage,
                    Screenshot = screenshot
                };
            }
            _ = SendAdditionalDataAsyncCore(control, _sendRequestState);
        }

        private async Task SendAdditionalDataAsyncCore(Control control = null, SendRequestState state = null)
        {
            state = state ?? _sendRequestState;
            SendRequestCompletedEventArgs eventArgs;
            try
            {
                var completed = state.SendAnonymousReportResult;
                if (completed != null && (completed.Error != null || completed.Cancelled))
                {
                    eventArgs = new SendRequestCompletedEventArgs(null, completed.Error, completed.Cancelled);
                }
                else
                {
                    var response = completed?.Result as Response;
                    if (response is ErrorResponse error) throw new Exception(error.Error);
                    if (!(response is NeedReportResponse))
                        eventArgs = new SendRequestCompletedEventArgs(response, null, false);
                    else
                    {
                        var additional = await SendAdditionalDataAsync(response.Context,
                            state.GetDetailedExceptionDescription()).ConfigureAwait(false);
                        if (additional is ErrorResponse additionalError) throw new Exception(additionalError.Error);
                        eventArgs = new SendRequestCompletedEventArgs(additional, null, false);
                    }
                }
            }
            catch (Exception ex)
            {
                eventArgs = new SendRequestCompletedEventArgs(null, ex, false);
            }

            if (control != null) control.BeginInvoke(SendRequestCompleted, new object[] { this, eventArgs });
            else SendRequestCompleted?.Invoke(this, eventArgs);
        }

        private Response SendAnonymousReport(ClientLib clientLib, CrashReporterDotNET.com.drdump.Application app, ExceptionDescription exception) =>
            SendAnonymousReportAsync(clientLib, app, exception).GetAwaiter().GetResult();

        private Task<Response> SendAnonymousReportAsync(ClientLib clientLib, CrashReporterDotNET.com.drdump.Application app, ExceptionDescription exception)
        {
            var body = new XElement(Ns + "SendAnonymousReport",
                ClientLibElement(clientLib), ApplicationElement(app), ExceptionDescriptionElement(exception));
            return SendAsync("SendAnonymousReport", body);
        }

        private Response SendAdditionalData(byte[] context, DetailedExceptionDescription data) =>
            SendAdditionalDataAsync(context, data).GetAwaiter().GetResult();

        private Task<Response> SendAdditionalDataAsync(byte[] context, DetailedExceptionDescription data)
        {
            var body = new XElement(Ns + "SendAdditionalData",
                new XElement(Ns + "context", context == null ? null : Convert.ToBase64String(context)),
                DetailedExceptionDescriptionElement(data));
            return SendAsync("SendAdditionalData", body);
        }

        private async Task<Response> SendAsync(string methodName, XElement body)
        {
            var envelope = new XElement(Soap + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soap12", Soap),
                new XElement(Soap + "Body", body));

            using var content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/soap+xml");
            using var request = new HttpRequestMessage(HttpMethod.Post, _serviceUri) { Content = content };
            request.Headers.Add("SOAPAction", $"{Ns}/IdolSoftware.DoctorDump.CrashReporterGate.CrashReporterReportUploader/{methodName}");

            using var httpResponse = await _httpClient.SendAsync(request).ConfigureAwait(false);
            var xml = await httpResponse.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (!httpResponse.IsSuccessStatusCode)
                throw new HttpRequestException($"Doctor Dump returned {(int)httpResponse.StatusCode} ({httpResponse.ReasonPhrase}).");

            var document = XDocument.Parse(xml);
            var result = document.Descendants().FirstOrDefault(e => e.Name.LocalName == methodName + "Result");
            return result == null ? new Response() : ParseResponse(result);
        }

        private static Response ParseResponse(XElement element)
        {
            var typeName = (string)element.Attribute(Xsi + "type");
            typeName = typeName == null ? null : typeName.Split(':').Last();

            Response response;
            if (typeName == "ErrorResponse") response = new ErrorResponse();
            else if (typeName == "NeedReportResponse") response = new NeedReportResponse();
            else if (typeName == "StopResponse") response = new StopResponse();
            else response = new Response();

            response.UrlToProblem = (string)element.Descendants().FirstOrDefault(e => e.Name.LocalName == "UrlToProblem");
            response.ClientID = (string)element.Descendants().FirstOrDefault(e => e.Name.LocalName == "ClientID");
            response.Context = ParseBytes(element, "Context");
            if (response is ErrorResponse error)
                error.Error = (string)element.Descendants().FirstOrDefault(e => e.Name.LocalName == "Error");
            return response;
        }

        private static byte[] ParseBytes(XElement parent, string localName)
        {
            var value = (string)parent.Descendants().FirstOrDefault(e => e.Name.LocalName == localName);
            return string.IsNullOrEmpty(value) ? null : Convert.FromBase64String(value);
        }

        private static XElement ClientLibElement(ClientLib value) => new XElement(Ns + "clientLib",
            new XElement(Ns + "V1", value.V1), new XElement(Ns + "V2", value.V2),
            new XElement(Ns + "V3", value.V3), new XElement(Ns + "V4", value.V4));

        private static XElement ApplicationElement(CrashReporterDotNET.com.drdump.Application value) => new XElement(Ns + "app",
            new XElement(Ns + "ApplicationGUID", value.ApplicationGUID), new XElement(Ns + "AppName", value.AppName),
            new XElement(Ns + "CompanyName", value.CompanyName), new XElement(Ns + "Email", value.Email),
            new XElement(Ns + "V1", value.V1), new XElement(Ns + "V2", value.V2),
            new XElement(Ns + "V3", value.V3), new XElement(Ns + "V4", value.V4),
            new XElement(Ns + "MainModule", value.MainModule));

        private static XElement ExceptionDescriptionElement(ExceptionDescription value) =>
            ExceptionDescriptionElement("exception", value);

        private static XElement ExceptionDescriptionElement(string name, ExceptionDescription value) => new XElement(Ns + name,
            new XElement(Ns + "ClrVersion", value.ClrVersion), new XElement(Ns + "CrashDate", value.CrashDate.ToString("o")),
            ExceptionInfoElement("Exception", value.Exception), new XElement(Ns + "ExceptionString", value.ExceptionString),
            new XElement(Ns + "OS", value.OS), new XElement(Ns + "PCID", value.PCID));

        private static XElement ExceptionInfoElement(string name, ExceptionInfo value)
        {
            if (value == null) return new XElement(Ns + name);
            var element = new XElement(Ns + name,
                new XElement(Ns + "HResult", value.HResult), new XElement(Ns + "Message", value.Message),
                new XElement(Ns + "Source", value.Source), new XElement(Ns + "StackTrace", value.StackTrace),
                new XElement(Ns + "Type", value.Type));
            if (value.InnerException != null)
                element.Add(ExceptionInfoElement("InnerException", value.InnerException));
            return element;
        }

        private static XElement DetailedExceptionDescriptionElement(DetailedExceptionDescription value) =>
            new XElement(Ns + "addInfo",
                new XElement(Ns + "DeveloperMessage", value.DeveloperMessage),
                ExceptionDescriptionElement("Exception", value.Exception),
                new XElement(Ns + "PngScreenShot", value.PngScreenShot == null ? null : Convert.ToBase64String(value.PngScreenShot)),
                new XElement(Ns + "UserDescription", value.UserDescription),
                new XElement(Ns + "UserEmail", value.UserEmail));

        public class SendRequestCompletedEventArgs : AsyncCompletedEventArgs
        {
            private readonly Response _result;
            internal SendRequestCompletedEventArgs(Response result, Exception exception, bool cancelled) : base(exception, cancelled, null) { _result = result; }
            public Response Result { get { RaiseExceptionIfNecessary(); return _result; } }
        }

        public sealed class SendAnonymousReportCompletedEventArgs : AsyncCompletedEventArgs
        {
            public SendAnonymousReportCompletedEventArgs(Response result, Exception error, bool cancelled, object userState)
                : base(error, cancelled, userState) { Result = result; }
            public Response Result { get; }
        }
    }
}
