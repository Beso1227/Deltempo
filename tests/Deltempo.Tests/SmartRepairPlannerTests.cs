using System.Linq;
using WinTempCleaner.Services;
using Xunit;

namespace Deltempo.Tests;

public class SmartRepairPlannerTests
{
    [Fact]
    public void HealthyAssessment_ProducesNoRepairs()
    {
        var result = new SystemHealthAssessmentResult();

        Assert.Empty(SmartRepairPlanner.Plan(result));
    }

    [Fact]
    public void FlaggedSubsystems_ProduceOnlyRepairTools()
    {
        var result = new SystemHealthAssessmentResult
        {
            ComponentStoreHealthy = false,
            SystemFilesHealthy = false,
            FilesystemHealthy = false,
            ServicingStackHealthy = false
        };

        var plan = SmartRepairPlanner.Plan(result);

        Assert.Equal(new[]
        {
            RepairToolType.DismRestoreHealth,
            RepairToolType.SfcScan,
            RepairToolType.ChkdskScan
        }, plan);
        Assert.DoesNotContain(RepairToolType.NetworkStackReset, plan);
        Assert.DoesNotContain(RepairToolType.WindowsUpdateReset, plan);
        Assert.DoesNotContain(RepairToolType.DismComponentCleanup, plan);
        Assert.DoesNotContain(RepairToolType.AutonomousFullRepair, plan);
    }

    [Fact]
    public void NullAssessment_ProducesNoRepairs()
    {
        Assert.Empty(SmartRepairPlanner.Plan(null));
    }

    [Fact]
    public void Reasons_ArePlainLanguage()
    {
        foreach (RepairToolType tool in SmartRepairPlanner.Plan(new SystemHealthAssessmentResult
        {
            ComponentStoreHealthy = false,
            SystemFilesHealthy = false,
            FilesystemHealthy = false
        }))
        {
            string reason = SmartRepairPlanner.Reason(tool);
            Assert.Contains(" ", reason);
            Assert.DoesNotContain("SFC", reason);
            Assert.DoesNotContain("DISM", reason);
            Assert.DoesNotContain("CHKDSK", reason);
        }
    }
}
