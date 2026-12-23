using Apps.Drupal.Polling;
using Apps.Drupal.Polling.Models;
using Apps.Drupal.Polling.Models.Requests;
using Blackbird.Applications.Sdk.Common.Exceptions;
using Blackbird.Applications.Sdk.Common.Polling;
using Tests.Drupal.Base;
using WireMock.RequestBuilders;
using WireMock.ResponseBuilders;
using WireMock.Server;

namespace Tests.Drupal;

[TestClass]
public class PollingTests : TestBase
{
    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnTranslationJobRequested_MissingMemory_InitializesWithoutFlying(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);
        var before = DateTime.UtcNow;

        // Act
        var result = await polling.OnTranslationJobRequested(
            new PollingEventRequest<DateMemory>(),
            new TranslationJobsPollingParameters());
        var after = DateTime.UtcNow;

        // Assert
        Assert.IsFalse(result.FlyBird);
        Assert.IsNull(result.Result);
        Assert.IsNotNull(result.Memory);
        Assert.IsTrue(result.Memory.LastPollingTime >= before);
        Assert.IsTrue(result.Memory.LastPollingTime <= after);
        Assert.IsEmpty(FixtureServer.Requests);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnTranslationJobRequested_MatchingTarget_ReturnsCapturedJobs(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);
        var memoryTime = DateTimeOffset.FromUnixTimeSeconds(Manifest.ReadJob.Created - 1).UtcDateTime;

        // Act
        var result = await polling.OnTranslationJobRequested(
            new PollingEventRequest<DateMemory>
            {
                Memory = new DateMemory { LastPollingTime = memoryTime }
            },
            new TranslationJobsPollingParameters { TargetLanguages = [Manifest.ReadJob.Target] });

        // Assert
        Assert.IsTrue(result.FlyBird);
        Assert.IsNotNull(result.Result);
        CollectionAssert.AreEquivalent(
            new[] { Manifest.ReadJob.Id, Manifest.UploadJob.Id, Manifest.StatusJob.Id },
            result.Result.Select(job => job.ContentId).ToArray());
        var request = FixtureServer.LastRequest("GET", "/api/tmgmt/blackbird/jobs");
        Assert.AreEqual((Manifest.ReadJob.Created - 1).ToString(), request.Query!["created"].Single());
        Assert.AreEqual("unprocessed", request.Query["state"].Single());
    }

    [TestMethod]
    public async Task OnTranslationJobRequested_JobFromTheNextPollWindow_IsLeftForTheNextPoll()
    {
        // Arrange
        var earlier = DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds();
        var later = DateTimeOffset.UtcNow.AddMinutes(1).ToUnixTimeSeconds();
        using var server = WireMockServer.Start();
        server.Given(Request.Create().WithPath("/api/tmgmt/blackbird/jobs").UsingGet())
            .RespondWith(Response.Create().WithHeader("Content-Type", "application/json").WithBody(
                $$"""[{"id":"1","created":"{{earlier}}"},{"id":"1","created":"{{earlier}}"},{"id":"2","created":"{{later}}"}]"""));
        var polling = new PollingList(CreateInvocationContext(server.Urls[0], "api-key"));

        // Act
        var result = await polling.OnTranslationJobRequested(
            new PollingEventRequest<DateMemory>
            {
                Memory = new DateMemory { LastPollingTime = DateTime.UtcNow.AddMinutes(-5) }
            },
            new TranslationJobsPollingParameters());

        // Assert
        Assert.IsTrue(result.FlyBird);
        Assert.AreEqual("1", result.Result!.Single().ContentId);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnTranslationJobRequested_ExcludedTarget_ReturnsNoJobs(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var result = await polling.OnTranslationJobRequested(
            new PollingEventRequest<DateMemory>
            {
                Memory = new DateMemory { LastPollingTime = DateTime.UnixEpoch }
            },
            new TranslationJobsPollingParameters { TargetLanguages = ["de"] });

        // Assert
        Assert.IsFalse(result.FlyBird);
        Assert.IsNull(result.Result);
        Assert.IsNotNull(result.Memory);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnTranslationJobRequested_ExistingMemory_AdvancesMemoryInUtc(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);
        var before = DateTime.UtcNow;

        // Act
        var result = await polling.OnTranslationJobRequested(
            new PollingEventRequest<DateMemory>
            {
                Memory = new DateMemory { LastPollingTime = DateTime.UnixEpoch }
            },
            new TranslationJobsPollingParameters());
        var after = DateTime.UtcNow;

        // Assert
        Assert.IsNotNull(result.Memory);
        Assert.AreEqual(DateTimeKind.Utc, result.Memory.LastPollingTime.Kind);
        Assert.IsTrue(result.Memory.LastPollingTime >= before);
        Assert.IsTrue(result.Memory.LastPollingTime <= after);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnJobStatusChanged_MissingMemory_RecordsBaselineWithoutFlying(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var result = await polling.OnJobStatusChanged(
            new PollingEventRequest<JobStatusMemory>(),
            new JobStatusChangedPollingParameters { Statuses = ["active", "rejected"] });

        // Assert
        Assert.IsFalse(result.FlyBird);
        Assert.IsNull(result.Result);
        Assert.IsNotNull(result.Memory);
        Assert.AreEqual("unprocessed", result.Memory.JobStatuses[Manifest.ReadJob.Id]);
        Assert.AreEqual("unprocessed", result.Memory.JobStatuses[Manifest.UploadJob.Id]);
        Assert.AreEqual("unprocessed", result.Memory.JobStatuses[Manifest.StatusJob.Id]);
        Assert.AreEqual(DateTimeKind.Utc, result.Memory.LastPollingTime.Kind);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnJobStatusChanged_MatchingStatusIdAndLabel_ReturnsChangedJob(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var result = await polling.OnJobStatusChanged(
            new PollingEventRequest<JobStatusMemory>
            {
                Memory = new JobStatusMemory
                {
                    LastPollingTime = DateTime.UtcNow.AddMinutes(-5),
                    JobStatuses = new Dictionary<string, string>
                    {
                        [Manifest.ReadJob.Id] = "rejected",
                        [Manifest.UploadJob.Id] = "unprocessed"
                    }
                }
            },
            new JobStatusChangedPollingParameters
            {
                Statuses = ["unprocessed", "completed"],
                JobId = Manifest.ReadJob.Id,
                JobLabelContains = "CAPTURE READ"
            });

        // Assert
        Assert.IsTrue(result.FlyBird);
        Assert.IsNotNull(result.Result);
        Assert.HasCount(1, result.Result);
        Assert.AreEqual(Manifest.ReadJob.Id, result.Result[0].ContentId);
        Assert.AreEqual("rejected", result.Result[0].PreviousStatus);
        Assert.AreEqual("unprocessed", result.Result[0].Status);
        Assert.AreEqual("unprocessed", result.Memory!.JobStatuses[Manifest.ReadJob.Id]);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnJobStatusChanged_UnchangedOrFilteredJobs_DoesNotFly(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var result = await polling.OnJobStatusChanged(
            new PollingEventRequest<JobStatusMemory>
            {
                Memory = new JobStatusMemory
                {
                    LastPollingTime = DateTime.UtcNow.AddMinutes(-5),
                    JobStatuses = new Dictionary<string, string>
                    {
                        [Manifest.ReadJob.Id] = "unprocessed",
                        [Manifest.UploadJob.Id] = "rejected"
                    }
                }
            },
            new JobStatusChangedPollingParameters
            {
                Statuses = ["completed"],
                JobLabelContains = "upload"
            });

        // Assert
        Assert.IsFalse(result.FlyBird);
        Assert.IsNull(result.Result);
        Assert.IsNotNull(result.Memory);
        Assert.AreEqual("unprocessed", result.Memory.JobStatuses[Manifest.UploadJob.Id]);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnJobStatusChanged_NewUnprocessedJob_FliesWithEmptyPreviousStatus(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var result = await polling.OnJobStatusChanged(
            new PollingEventRequest<JobStatusMemory>
            {
                Memory = new JobStatusMemory
                {
                    LastPollingTime = DateTime.UtcNow.AddMinutes(-5),
                    JobStatuses = new Dictionary<string, string>
                    {
                        [Manifest.UploadJob.Id] = "unprocessed"
                    }
                }
            },
            new JobStatusChangedPollingParameters
            {
                Statuses = ["unprocessed"],
                JobId = Manifest.ReadJob.Id
            });

        // Assert
        Assert.IsTrue(result.FlyBird);
        Assert.IsNotNull(result.Result);
        Assert.HasCount(1, result.Result);
        Assert.AreEqual(Manifest.ReadJob.Id, result.Result[0].ContentId);
        Assert.AreEqual(string.Empty, result.Result[0].PreviousStatus);
        Assert.AreEqual("unprocessed", result.Result[0].Status);
    }

    [TestMethod]
    [DrupalVersionDataSource]
    public async Task OnJobStatusChanged_NoStatuses_ThrowsWithoutCallingDrupal(int version)
    {
        // Arrange
        var context = StartFixture(version);
        var polling = new PollingList(context);

        // Act
        var exception = await Assert.ThrowsExactlyAsync<PluginMisconfigurationException>(() =>
            polling.OnJobStatusChanged(
                new PollingEventRequest<JobStatusMemory>(),
                new JobStatusChangedPollingParameters()));

        // Assert
        StringAssert.Contains(exception.Message, "Select at least one status");
        Assert.IsEmpty(FixtureServer.Requests);
    }
}
