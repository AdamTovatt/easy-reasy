using System.Net;
using EasyReasy.Commands.Kiota.Tests.Models;
using Microsoft.Kiota.Abstractions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace EasyReasy.Commands.Kiota.Tests
{
    [TestClass]
    public class RequestAdapterExtensionsTests
    {
        private const string Written = """{ "notes": null, "lines": [ { "unitPrice": 1.50 } ] }""";

        private static readonly JsonBody<Order> Body = new RequestBody(Written, RequestBodyOrigin.Inline).ReadAs(Order.CreateFromDiscriminatorValue);

        [TestMethod]
        [DataRow(Method.POST)]
        [DataRow(Method.PUT)]
        [DataRow(Method.PATCH)]
        public async Task SendJsonAsync_RequestTheClientBuilt_CarriesTheBodyAsWritten(Method method)
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.OK, """{"year":2026}""");
            RequestInformation request = ScriptedApi.Request(method);
            request.SetContentFromParsable(api.Adapter, "application/json", Body.Model);

            Order? answer = await api.Adapter.SendJsonAsync(request, Body, Order.CreateFromDiscriminatorValue, CancellationToken.None);

            Assert.AreEqual(Written, api.SentBody);
            Assert.AreEqual("application/json", api.SentContentType);
            Assert.AreEqual(2026, answer?.Year);
        }

        [TestMethod]
        public async Task SendJsonForListAsync_ListAnswered_ReadsEveryEntry()
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.OK, """[{"year":1},{"year":2}]""");

            List<Order>? answer = await api.Adapter.SendJsonForListAsync(
                ScriptedApi.Request(Method.POST), Body, Order.CreateFromDiscriminatorValue, CancellationToken.None);

            Assert.AreEqual(Written, api.SentBody);
            CollectionAssert.AreEqual(new int?[] { 1, 2 }, answer?.Select(order => order.Year).ToArray());
        }

        [TestMethod]
        public async Task SendJsonForListAsync_EmptyListAnswered_IsAnEmptyListRatherThanNone()
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.OK, "[]");

            List<Order>? answer = await api.Adapter.SendJsonForListAsync(
                ScriptedApi.Request(Method.POST), Body, Order.CreateFromDiscriminatorValue, CancellationToken.None);

            Assert.AreEqual(0, answer?.Count);
        }

        [TestMethod]
        public async Task SendJson_NoContentAnswered_IsNull()
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.NoContent, string.Empty);

            Assert.IsNull(await api.Adapter.SendJsonAsync(
                ScriptedApi.Request(Method.POST), Body, Order.CreateFromDiscriminatorValue, CancellationToken.None));
            Assert.IsNull(await api.Adapter.SendJsonForListAsync(
                ScriptedApi.Request(Method.POST), Body, Order.CreateFromDiscriminatorValue, CancellationToken.None));
        }

        [TestMethod]
        public async Task SendJsonAsync_NothingToRead_SendsTheBody()
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.NoContent, string.Empty);

            await api.Adapter.SendJsonAsync(ScriptedApi.Request(Method.PUT), Body, CancellationToken.None);

            Assert.AreEqual(Written, api.SentBody);
        }

        [TestMethod]
        [DataRow(Method.GET)]
        [DataRow(Method.DELETE)]
        public async Task SendJsonAsync_MethodThatCarriesNoBody_IsAMistakeInTheCommand(Method method)
        {
            ScriptedApi api = new ScriptedApi(HttpStatusCode.OK, "{}");

            await Assert.ThrowsExceptionAsync<InvalidOperationException>(
                () => api.Adapter.SendJsonAsync(ScriptedApi.Request(method), Body, CancellationToken.None));
        }
    }
}
