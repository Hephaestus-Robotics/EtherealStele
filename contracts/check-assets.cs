#:project ../EtherealStele/EtherealStele.csproj
#:property PublishAot=false
using System.IO.Compression;
using EtherealStele;

var directory = Directory.CreateTempSubdirectory("stele-assets-");
var delegatePath = Path.Combine(directory.FullName, "delegate");
var otherPath = Path.Combine(directory.FullName, "other");
try
{
    var keys = new DelegateKeyStore(delegatePath, "test password");
    var wallet = new EciesKeyWrapper(keys);
    var contentKey = ContentKeys.Generate();
    var wrapped = new EciesKeyWrapper().Wrap(contentKey, keys.GetPublicKey());
    var unwrapped = wallet.Unwrap(wrapped);
    Check(contentKey.SequenceEqual(unwrapped));
    Check(contentKey.SequenceEqual(wallet.Unwrap(wrapped)));
    Reject(() => new EciesKeyWrapper(new DelegateKeyStore(otherPath, "test password")).Unwrap(wrapped));

    var damagedEnvelope = wrapped.Payload.ToArray();
    damagedEnvelope[^1] ^= 1;
    Reject(() => wallet.Unwrap(new WrappedContentKey(damagedEnvelope)));

    using var zip = new MemoryStream();
    using (var archive = new ZipArchive(zip, ZipArchiveMode.Create, leaveOpen: true))
    using (var entry = new StreamWriter(archive.CreateEntry("demo.txt").Open()))
        entry.Write("EtherealStele");

    var container = new AssetPackager().Package(31337, new EthAddress(new string('1', 40)),
        new ProductId(42), zip.ToArray(), contentKey);
    using var serialized = new MemoryStream();
    await container.WriteAsync(serialized);
    serialized.Position = 0;
    var loaded = await AssetContainer.ReadAsync(serialized);
    var decryptor = new AssetDecryptor();
    Check(loaded.Header.ProductId == new ProductId(42));
    Check(zip.ToArray().SequenceEqual(decryptor.Decrypt(loaded, unwrapped)));
    Reject(() => decryptor.Decrypt(loaded, ContentKeys.Generate()));
    Reject(() => decryptor.Decrypt(loaded with { Header = loaded.Header with { ProductId = new ProductId(43) } }, unwrapped));
    loaded.Ciphertext[0] ^= 1;
    Reject(() => decryptor.Decrypt(loaded, unwrapped));
    Console.WriteLine("Asset round-trip and tamper checks passed.");
}
finally
{
    File.Delete(delegatePath);
    File.Delete(otherPath);
    directory.Delete();
}

static void Check(bool condition)
{
    if (!condition)
        throw new InvalidOperationException("Asset smoke check failed.");
}

static void Reject(Action operation)
{
    try
    {
        operation();
    }
    catch (AssetDecryptionException)
    {
        return;
    }

    throw new InvalidOperationException("Accepted invalid asset data.");
}
