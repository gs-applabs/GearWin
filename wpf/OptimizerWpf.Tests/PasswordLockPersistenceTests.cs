using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class PasswordLockPersistenceTests
    {
        [Fact]
        public void AFailedSaveNeitherSetsNorRemovesTheLock()
        {
            var settings = AppSettingsService.Current;
            var original = (settings.PwdVaultSalt, settings.PwdVaultHash);
            try
            {
                (settings.PwdVaultSalt, settings.PwdVaultHash) = (null, null);
                Assert.False(PasswordVaultLock.TrySet("correct horse", () => false));
                Assert.False(PasswordVaultLock.IsSet);
                Assert.True(PasswordVaultLock.TrySet("correct horse", () => true));
                Assert.False(PasswordVaultLock.TryClear(() => false));
                Assert.True(PasswordVaultLock.Verify("correct horse"));
                Assert.True(PasswordVaultLock.TryClear(() => true));
                Assert.False(PasswordVaultLock.IsSet);
            }
            finally { (settings.PwdVaultSalt, settings.PwdVaultHash) = original; }
        }
    }
}
