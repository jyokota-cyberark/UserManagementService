using System.Text;
using System.Text.Json;
using UserManagementService.Models;

namespace UserManagementService.Services;

public interface IPolicyEvaluationService
{
    Task<PolicyEvaluationResult> EvaluatePolicyAsync(
        int userId, 
        PolicyEvaluationMode mode = PolicyEvaluationMode.Synchronous,
        TimeSpan? timeout = null,
        JobPriority priority = JobPriority.Normal);
        
    Task<bool> RegisterCallbackAsync(string correlationId, string callbackUrl);
}

public class PolicyEvaluationService : IPolicyEvaluationService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<PolicyEvaluationService> _logger;
    
    private readonly TimeSpan _defaultSyncTimeout = TimeSpan.FromSeconds(3);

    public PolicyEvaluationService(
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration,
        ILogger<PolicyEvaluationService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _configuration = configuration;
        _logger = logger;
    }
    
    public async Task<PolicyEvaluationResult> EvaluatePolicyAsync(
        int userId,
        PolicyEvaluationMode mode = PolicyEvaluationMode.Synchronous,
        TimeSpan? timeout = null,
        JobPriority priority = JobPriority.Normal)
    {
        var correlationId = Guid.NewGuid().ToString();
        var applicationServiceUrl = _configuration["Services:ApplicationService:BaseUrl"] 
            ?? "http://localhost:5002";
        
        try
        {
            if (mode == PolicyEvaluationMode.Synchronous)
            {
                return await EvaluateSynchronouslyAsync(
                    userId, 
                    applicationServiceUrl, 
                    correlationId,
                    timeout ?? _defaultSyncTimeout);
            }
            else
            {
                return await EvaluateAsynchronouslyAsync(
                    userId,
                    applicationServiceUrl,
                    correlationId,
                    priority);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, 
                "Error evaluating policy for user {UserId} (mode: {Mode}, correlationId: {CorrelationId})",
                userId, mode, correlationId);
            
            return new PolicyEvaluationResult
            {
                Success = false,
                CorrelationId = correlationId,
                ErrorMessage = $"Policy evaluation failed: {ex.Message}",
                Mode = mode
            };
        }
    }
    
    private async Task<PolicyEvaluationResult> EvaluateSynchronouslyAsync(
        int userId,
        string baseUrl,
        string correlationId,
        TimeSpan timeout)
    {
        var client = _httpClientFactory.CreateClient();
        client.Timeout = timeout;
        
        var requestUrl = $"{baseUrl}/api/policy/evaluate-sync";
        var requestBody = new
        {
            userId,
            correlationId
        };
        
        _logger.LogInformation(
            "Starting synchronous policy evaluation for user {UserId} with {Timeout}ms timeout",
            userId, timeout.TotalMilliseconds);
        
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        
        try
        {
            var content = new StringContent(
                JsonSerializer.Serialize(requestBody),
                Encoding.UTF8,
                "application/json");
            
            var response = await client.PostAsync(requestUrl, content);
            stopwatch.Stop();
            
            if (response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync();
                var policyData = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(responseBody);
                
                _logger.LogInformation(
                    "Synchronous policy evaluation completed for user {UserId} in {ElapsedMs}ms",
                    userId, stopwatch.ElapsedMilliseconds);
                
                return new PolicyEvaluationResult
                {
                    Success = true,
                    Mode = PolicyEvaluationMode.Synchronous,
                    CorrelationId = correlationId,
                    EffectivePolicyJson = responseBody,
                    DurationMs = (int)stopwatch.ElapsedMilliseconds
                };
            }
            else
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                _logger.LogWarning(
                    "Synchronous policy evaluation failed for user {UserId}: {StatusCode} - {Error}",
                    userId, response.StatusCode, errorBody);
                
                return new PolicyEvaluationResult
                {
                    Success = false,
                    Mode = PolicyEvaluationMode.Synchronous,
                    CorrelationId = correlationId,
                    ErrorMessage = $"HTTP {response.StatusCode}: {errorBody}",
                    DurationMs = (int)stopwatch.ElapsedMilliseconds
                };
            }
        }
        catch (TaskCanceledException)
        {
            stopwatch.Stop();
            _logger.LogWarning(
                "Synchronous policy evaluation timed out for user {UserId} after {TimeoutMs}ms",
                userId, timeout.TotalMilliseconds);
            
            // Fall back to async mode
            _logger.LogInformation(
                "Falling back to asynchronous mode for user {UserId}",
                userId);
            
            return await EvaluateAsynchronouslyAsync(
                userId,
                baseUrl,
                correlationId,
                JobPriority.High); // Elevated priority since sync failed
        }
        catch (HttpRequestException ex)
        {
            stopwatch.Stop();
            _logger.LogError(ex,
                "HTTP error during synchronous policy evaluation for user {UserId}",
                userId);
            
            return new PolicyEvaluationResult
            {
                Success = false,
                Mode = PolicyEvaluationMode.Synchronous,
                CorrelationId = correlationId,
                ErrorMessage = $"HTTP request failed: {ex.Message}",
                DurationMs = (int)stopwatch.ElapsedMilliseconds
            };
        }
    }
    
    private async Task<PolicyEvaluationResult> EvaluateAsynchronouslyAsync(
        int userId,
        string baseUrl,
        string correlationId,
        JobPriority priority)
    {
        var client = _httpClientFactory.CreateClient();
        var requestUrl = $"{baseUrl}/api/policy/evaluate-async";
        
        // Get callback URL for this service
        var callbackUrl = _configuration["Services:UserManagement:BaseUrl"] 
            ?? "http://localhost:5003";
        callbackUrl += "/api/policy-callback";
        
        var requestBody = new
        {
            userId,
            correlationId,
            priority = priority.ToString(),
            callbackUrl
        };
        
        _logger.LogInformation(
            "Starting asynchronous policy evaluation for user {UserId} (priority: {Priority})",
            userId, priority);
        
        try
        {
            var content = new StringContent(
                JsonSerializer.Serialize(requestBody),
                Encoding.UTF8,
                "application/json");
            
            var response = await client.PostAsync(requestUrl, content);
            
            if (response.IsSuccessStatusCode)
            {
                var responseBody = await response.Content.ReadAsStringAsync();
                var result = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(responseBody);
                
                var jobId = result?["jobId"].GetString();
                
                _logger.LogInformation(
                    "Asynchronous policy evaluation queued for user {UserId} with jobId {JobId}",
                    userId, jobId);
                
                return new PolicyEvaluationResult
                {
                    Success = true,
                    Mode = PolicyEvaluationMode.Asynchronous,
                    CorrelationId = correlationId,
                    JobId = jobId,
                    IsPending = true
                };
            }
            else
            {
                var errorBody = await response.Content.ReadAsStringAsync();
                _logger.LogError(
                    "Failed to queue asynchronous policy evaluation for user {UserId}: {StatusCode} - {Error}",
                    userId, response.StatusCode, errorBody);
                
                return new PolicyEvaluationResult
                {
                    Success = false,
                    Mode = PolicyEvaluationMode.Asynchronous,
                    CorrelationId = correlationId,
                    ErrorMessage = $"HTTP {response.StatusCode}: {errorBody}"
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Error queueing asynchronous policy evaluation for user {UserId}",
                userId);
            
            return new PolicyEvaluationResult
            {
                Success = false,
                Mode = PolicyEvaluationMode.Asynchronous,
                CorrelationId = correlationId,
                ErrorMessage = $"Failed to queue async job: {ex.Message}"
            };
        }
    }
    
    public Task<bool> RegisterCallbackAsync(string correlationId, string callbackUrl)
    {
        // In-memory callback registration (could be stored in Redis/DB for production)
        _logger.LogInformation(
            "Callback registered for correlation {CorrelationId}: {Url}",
            correlationId, callbackUrl);
        
        return Task.FromResult(true);
    }
}
