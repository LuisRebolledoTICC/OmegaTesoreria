using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

namespace OmegaTesoreria.Api.Services;

public interface IR2StorageService
{
    bool IsConfigured { get; }
    string? BucketName { get; }
    Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken cancellationToken = default);
    Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default);
    Task<R2ObjectResult?> GetObjectAsync(string objectKey, CancellationToken cancellationToken = default);
    Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default);
}

public sealed class R2ObjectResult : IDisposable
{
    private readonly GetObjectResponse _response;

    public R2ObjectResult(GetObjectResponse response)
    {
        _response = response;
    }

    public Stream Content => _response.ResponseStream;
    public string ContentType => string.IsNullOrWhiteSpace(_response.Headers?.ContentType)
        ? "application/octet-stream"
        : _response.Headers.ContentType;
    public long ContentLength => _response.ContentLength;

    public void Dispose()
    {
        _response.Dispose();
    }
}

public class R2StorageService : IR2StorageService
{
    private readonly string? _bucketName;
    private readonly IAmazonS3? _s3Client;

    public R2StorageService(IConfiguration configuration)
    {
        var accountId = GetConfigValue(configuration, "R2_ACCOUNT_ID", "R2:AccountId");
        var accessKeyId = GetConfigValue(configuration, "R2_ACCESS_KEY_ID", "R2:AccessKeyId");
        var secretAccessKey = GetConfigValue(configuration, "R2_SECRET_ACCESS_KEY", "R2:SecretAccessKey");
        var bucketName = GetConfigValue(configuration, "R2_BUCKET_NAME", "R2:BucketName");
        var endpoint = GetConfigValue(configuration, "R2_ENDPOINT", "R2:Endpoint");

        if (string.IsNullOrWhiteSpace(endpoint) && !string.IsNullOrWhiteSpace(accountId))
        {
            endpoint = $"https://{accountId.Trim()}.r2.cloudflarestorage.com";
        }

        if (!string.IsNullOrWhiteSpace(accessKeyId) &&
            !string.IsNullOrWhiteSpace(secretAccessKey) &&
            !string.IsNullOrWhiteSpace(bucketName) &&
            !string.IsNullOrWhiteSpace(endpoint))
        {
            _bucketName = bucketName.Trim();

            var credentials = new BasicAWSCredentials(accessKeyId.Trim(), secretAccessKey.Trim());
            var s3Config = new AmazonS3Config
            {
                ServiceURL = endpoint.Trim(),
                ForcePathStyle = true,
                RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
                ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED
            };

            _s3Client = new AmazonS3Client(credentials, s3Config);
        }
    }

    private static string? GetConfigValue(IConfiguration configuration, string envKey, string configKey)
    {
        var envVal = Environment.GetEnvironmentVariable(envKey);
        if (!string.IsNullOrWhiteSpace(envVal))
            return envVal;
        var cfgVal = configuration[configKey];
        return string.IsNullOrWhiteSpace(cfgVal) ? null : cfgVal;
    }

    public bool IsConfigured => _s3Client != null && !string.IsNullOrWhiteSpace(_bucketName);
    public string? BucketName => _bucketName;

    private (IAmazonS3 Client, string Bucket) EnsureClient()
    {
        if (_s3Client == null || string.IsNullOrWhiteSpace(_bucketName))
            throw new InvalidOperationException("El almacenamiento en Cloudflare R2 no está configurado en las variables de entorno del servidor (R2_ACCOUNT_ID, R2_ACCESS_KEY_ID, R2_SECRET_ACCESS_KEY, R2_BUCKET_NAME, R2_ENDPOINT).");

        return (_s3Client, _bucketName);
    }

    public async Task UploadAsync(string objectKey, Stream content, string contentType, CancellationToken cancellationToken = default)
    {
        var (client, bucket) = EnsureClient();

        Stream uploadStream = content;
        MemoryStream? tempBuffer = null;

        try
        {
            if (!content.CanSeek)
            {
                tempBuffer = new MemoryStream();
                await content.CopyToAsync(tempBuffer, cancellationToken);
                tempBuffer.Position = 0;
                uploadStream = tempBuffer;
            }
            else
            {
                content.Position = 0;
            }

            var putRequest = new PutObjectRequest
            {
                BucketName = bucket,
                Key = objectKey,
                InputStream = uploadStream,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                DisablePayloadSigning = true,
                DisableDefaultChecksumValidation = true
            };

            await client.PutObjectAsync(putRequest, cancellationToken);
        }
        finally
        {
            if (tempBuffer != null)
                await tempBuffer.DisposeAsync();
        }
    }

    public async Task<bool> ExistsAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var (client, bucket) = EnsureClient();
        try
        {
            await client.GetObjectMetadataAsync(new GetObjectMetadataRequest
            {
                BucketName = bucket,
                Key = objectKey
            }, cancellationToken);
            return true;
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }
    }

    public async Task<R2ObjectResult?> GetObjectAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var (client, bucket) = EnsureClient();
        try
        {
            var response = await client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = bucket,
                Key = objectKey
            }, cancellationToken);
            return new R2ObjectResult(response);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    public async Task DeleteAsync(string objectKey, CancellationToken cancellationToken = default)
    {
        var (client, bucket) = EnsureClient();
        await client.DeleteObjectAsync(new DeleteObjectRequest
        {
            BucketName = bucket,
            Key = objectKey
        }, cancellationToken);
    }
}
