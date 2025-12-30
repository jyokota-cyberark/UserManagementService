// Performance Testing Dashboard JavaScript

let signalRConnection = null;
let currentTestRunId = null;
let comparisonCharts = {};

// Initialize SignalR connection
async function initializeSignalR() {
    signalRConnection = new signalR.HubConnectionBuilder()
        .withUrl("/hubs/performance-testing")
        .withAutomaticReconnect()
        .build();

    signalRConnection.on("ReceiveProgressUpdate", (update) => {
        updateTestProgress(update);
    });

    signalRConnection.on("ReceiveCompleted", (metrics) => {
        completeTest(metrics);
    });

    signalRConnection.on("ReceiveError", (errorMessage) => {
        showErrorToast(errorMessage);
    });

    try {
        await signalRConnection.start();
        console.log("SignalR connected");
    } catch (err) {
        console.error("SignalR connection error:", err);
    }
}

// Seed dataset
async function seedDataset(scenario) {
    const btnId = `btn-${scenario}`;
    const spinnerId = `spinner-${scenario}`;
    const btn = document.getElementById(btnId);
    const spinner = document.getElementById(spinnerId);

    btn.disabled = true;
    spinner.style.display = 'inline-block';

    try {
        const response = await fetch(`/api/perf-tests/seed/${scenario}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' }
        });

        if (response.ok) {
            const data = await response.json();
            currentTestRunId = data.testRunId;
            showSuccessToast(`${scenario.toUpperCase()} dataset seeding started. ID: ${data.testRunId}`);

            // Poll for completion
            pollSeedProgress(data.testRunId, scenario);
        } else {
            showErrorToast(`Failed to seed ${scenario} dataset`);
        }
    } catch (error) {
        showErrorToast(`Error: ${error.message}`);
    } finally {
        btn.disabled = false;
        spinner.style.display = 'none';
    }
}

// Poll seed progress
async function pollSeedProgress(testRunId, scenario, attempt = 0) {
    const maxAttempts = 120;
    const statusDiv = document.getElementById('seed-status');
    const progressBar = document.getElementById('seed-progress-bar');
    const progressText = document.getElementById('seed-progress-text');
    const progressDetails = document.getElementById('seed-details');

    statusDiv.style.display = 'block';

    try {
        const response = await fetch(`/api/perf-tests/${testRunId}/status`);
        const data = await response.json();

        const progress = data.progress ? (data.progress.current / data.progress.total) * 100 : 0;
        progressBar.style.width = progress + '%';
        progressText.textContent = Math.round(progress) + '%';
        progressDetails.textContent = `Users seeded: ${data.progress?.current || 0} / ${data.progress?.total || 0}`;

        if (data.status === 'Completed') {
            showSuccessToast(`${scenario.toUpperCase()} dataset seeded successfully!`);
            statusDiv.style.display = 'none';
        } else if (data.status === 'Failed') {
            showErrorToast(`Failed to seed ${scenario} dataset`);
            statusDiv.style.display = 'none';
        } else if (attempt < maxAttempts) {
            // Continue polling with exponential backoff
            const delay = Math.min(100 + attempt * 50, 2000);
            setTimeout(() => pollSeedProgress(testRunId, scenario, attempt + 1), delay);
        }
    } catch (error) {
        console.error('Poll error:', error);
    }
}

// Run test
async function runTest() {
    if (!currentTestRunId) {
        showErrorToast('Please seed a dataset first');
        return;
    }

    const testMode = document.querySelector('input[name="testMode"]:checked').value;
    const enableConcurrent = document.getElementById('enable-concurrent').checked;
    const concurrentCount = enableConcurrent ? parseInt(document.getElementById('concurrent-count').value) : 0;

    const progressSection = document.getElementById('test-progress-section');
    progressSection.style.display = 'block';

    try {
        const response = await fetch(`/api/perf-tests/run/${currentTestRunId}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                testMode: testMode,
                concurrentChanges: concurrentCount
            })
        });

        if (response.ok) {
            const data = await response.json();
            showSuccessToast('Test started!');

            // Subscribe to updates
            if (signalRConnection && signalRConnection.state === signalR.HubConnectionState.Connected) {
                await signalRConnection.invoke("SubscribeToTestRun", currentTestRunId);
            }

            // Poll for progress
            pollTestProgress(currentTestRunId);
        } else {
            showErrorToast('Failed to start test');
        }
    } catch (error) {
        showErrorToast(`Error: ${error.message}`);
    }
}

// Poll test progress
async function pollTestProgress(testRunId, attempt = 0) {
    const maxAttempts = 300;

    try {
        const response = await fetch(`/api/perf-tests/${testRunId}/status`);
        const data = await response.json();

        const progress = data.progress ? (data.progress.current / data.progress.total) * 100 : 0;
        const progressBar = document.getElementById('test-progress-bar');
        const progressText = document.getElementById('test-progress-text');

        progressBar.style.width = progress + '%';
        progressText.textContent = Math.round(progress) + '%';

        // Update detailed progress
        document.getElementById('current-batch').textContent = Math.ceil(data.progress?.current / 1000) || 0;
        document.getElementById('elapsed-time').textContent = (data.elapsedSeconds || 0) + 's';

        if (data.status === 'Completed') {
            completeTest(testRunId);
        } else if (data.status === 'Failed') {
            showErrorToast('Test failed');
            document.getElementById('test-progress-section').style.display = 'none';
        } else if (attempt < maxAttempts) {
            const delay = Math.min(100 + attempt * 30, 3000);
            setTimeout(() => pollTestProgress(testRunId, attempt + 1), delay);
        }
    } catch (error) {
        console.error('Poll error:', error);
    }
}

// Complete test and load results
async function completeTest(testRunId) {
    document.getElementById('test-progress-section').style.display = 'none';
    showSuccessToast('Test completed! Loading results...');

    try {
        const response = await fetch(`/api/perf-tests/${testRunId}/results`);
        const data = await response.json();

        // Display metrics
        displayResults(data);
        loadBottleneckAnalysis(testRunId);

        // Switch to results tab
        document.getElementById('results-tab').click();
    } catch (error) {
        showErrorToast(`Error loading results: ${error.message}`);
    }
}

// Display test results
function displayResults(data) {
    const container = document.getElementById('results-container');
    const noMessage = document.getElementById('no-results-message');
    const metrics = data.metrics;

    // Update metric cards
    document.getElementById('metric-total-time').textContent = metrics.totalExecutionTimeMs + 'ms';
    document.getElementById('metric-throughput').textContent = Math.round(metrics.throughputUsersPerSec) + ' users/sec';
    document.getElementById('metric-cache-hit').textContent = (metrics.cacheHitRatio * 100).toFixed(1) + '%';
    document.getElementById('metric-perm-calc').textContent = metrics.avgPermissionCalculationTimeMs.toFixed(2) + 'ms';

    // Populate detailed table
    const tbody = document.getElementById('results-tbody');
    tbody.innerHTML = `
        <tr>
            <td>Total Execution Time</td>
            <td>${metrics.totalExecutionTimeMs}</td>
            <td>ms</td>
            <td><span class="badge bg-success">Baseline</span></td>
        </tr>
        <tr>
            <td>Time Per Batch</td>
            <td>${metrics.timePerBatchMs.toFixed(2)}</td>
            <td>ms</td>
            <td></td>
        </tr>
        <tr>
            <td>Throughput</td>
            <td>${metrics.throughputUsersPerSec.toFixed(2)}</td>
            <td>users/sec</td>
            <td></td>
        </tr>
        <tr>
            <td>Cache Hit Ratio</td>
            <td>${(metrics.cacheHitRatio * 100).toFixed(1)}</td>
            <td>%</td>
            <td>${metrics.cacheHitRatio >= 0.8 ? '<span class="badge bg-success">Good</span>' : '<span class="badge bg-warning">Needs improvement</span>'}</td>
        </tr>
        <tr>
            <td>Avg Permission Calculation</td>
            <td>${metrics.avgPermissionCalculationTimeMs.toFixed(2)}</td>
            <td>ms</td>
            <td></td>
        </tr>
        <tr>
            <td>Memory Peak</td>
            <td>${metrics.memoryPeakMb.toFixed(2)}</td>
            <td>MB</td>
            <td></td>
        </tr>
        <tr>
            <td>Database Query Time</td>
            <td>${metrics.databaseQueryTimeMs}</td>
            <td>ms</td>
            <td></td>
        </tr>
        <tr>
            <td>Failed Batches</td>
            <td>${metrics.failedBatchCount}</td>
            <td>count</td>
            <td>${metrics.failedBatchCount === 0 ? '<span class="badge bg-success">None</span>' : '<span class="badge bg-danger">' + metrics.failedBatchCount + '</span>'}</td>
        </tr>
    `;

    noMessage.style.display = 'none';
    container.style.display = 'block';
}

// Load bottleneck analysis
async function loadBottleneckAnalysis(testRunId) {
    try {
        const response = await fetch(`/api/perf-tests/bottleneck-analysis/${testRunId}`);
        const analysis = await response.json();

        displayBottleneckAnalysis(analysis);
    } catch (error) {
        console.error('Error loading bottleneck analysis:', error);
    }
}

// Display bottleneck analysis
function displayBottleneckAnalysis(analysis) {
    const container = document.getElementById('analysis-container');
    const noMessage = document.getElementById('no-analysis-message');

    // Display recommendations
    const recommendationsList = document.getElementById('recommendations-list');
    recommendationsList.innerHTML = analysis.recommendations.map(rec => `
        <div class="list-group-item">
            <p class="mb-0">${rec}</p>
        </div>
    `).join('');

    // Display slowest roles
    const slowestRolesTbody = document.getElementById('slowest-roles-tbody');
    slowestRolesTbody.innerHTML = (analysis.slowestRoleHierarchies || []).map(role => `
        <tr>
            <td><small>${role.roleName}</small></td>
            <td>${role.hierarchyDepth}</td>
            <td>${role.permissionCount}</td>
            <td>${role.userCount}</td>
            <td>${role.calculationTimeMs.toFixed(2)}ms</td>
        </tr>
    `).join('');

    // Create permission calculation chart
    if (analysis.permissionCalculationPercentiles) {
        createPermissionCalcChart(analysis.permissionCalculationPercentiles);
    }

    // Create cache performance chart
    if (analysis.cacheMetrics) {
        createCacheHealthChart(analysis.cacheMetrics);
    }

    // Create batch processing chart
    if (analysis.batchProcessingTimes) {
        createBatchProcessingChart(analysis.batchProcessingTimes);
    }

    noMessage.style.display = 'none';
    container.style.display = 'block';
}

// Create permission calculation chart
function createPermissionCalcChart(data) {
    const ctx = document.getElementById('permission-calc-chart').getContext('2d');
    
    if (comparisonCharts['permissionCalc']) {
        comparisonCharts['permissionCalc'].destroy();
    }

    comparisonCharts['permissionCalc'] = new Chart(ctx, {
        type: 'bar',
        data: {
            labels: ['P50', 'P90', 'P99'],
            datasets: [{
                label: 'Permission Calculation Time (ms)',
                data: [data.p50 || 0, data.p90 || 0, data.p99 || 0],
                backgroundColor: ['#198754', '#ffc107', '#dc3545']
            }]
        },
        options: {
            responsive: true,
            plugins: {
                legend: { display: false }
            }
        }
    });
}

// Create cache performance chart
function createCacheHealthChart(cacheMetrics) {
    const ctx = document.getElementById('cache-hit-ratio-chart').getContext('2d');
    
    if (comparisonCharts['cacheHealth']) {
        comparisonCharts['cacheHealth'].destroy();
    }

    const hitRatio = cacheMetrics.hitRatio * 100;

    comparisonCharts['cacheHealth'] = new Chart(ctx, {
        type: 'doughnut',
        data: {
            labels: ['Cache Hits', 'Cache Misses'],
            datasets: [{
                data: [hitRatio, 100 - hitRatio],
                backgroundColor: ['#198754', '#e9ecef']
            }]
        },
        options: {
            responsive: true,
            plugins: {
                legend: { position: 'bottom' }
            }
        }
    });

    // Update health status
    const healthDiv = document.getElementById('cache-health-status');
    const status = cacheMetrics.recommendations || 'Unknown status';
    healthDiv.innerHTML = `<strong>Status:</strong> ${status}<br><strong>Hit Ratio:</strong> ${hitRatio.toFixed(1)}%`;
}

// Create batch processing chart
function createBatchProcessingChart(batchData) {
    const ctx = document.getElementById('batch-processing-chart').getContext('2d');
    
    if (comparisonCharts['batchProcessing']) {
        comparisonCharts['batchProcessing'].destroy();
    }

    comparisonCharts['batchProcessing'] = new Chart(ctx, {
        type: 'bar',
        data: {
            labels: ['Avg', 'Min', 'Max'],
            datasets: [{
                label: 'Batch Processing Time (ms)',
                data: [
                    batchData.avgTimePerBatch || 0,
                    batchData.minTimePerBatch || 0,
                    batchData.maxTimePerBatch || 0
                ],
                backgroundColor: '#0d6efd'
            }]
        },
        options: {
            responsive: true,
            plugins: {
                legend: { display: false }
            }
        }
    });
}

// Load comparison
async function loadComparison() {
    const scenario = document.getElementById('compare-scenario').value;
    const limit = document.getElementById('compare-limit').value;

    try {
        const response = await fetch(`/api/perf-tests/compare?scenario=${scenario}&limit=${limit}`);
        const runs = await response.json();

        if (runs && runs.length > 0) {
            createComparisonCharts(runs);
        } else {
            showErrorToast('No data available for comparison');
        }
    } catch (error) {
        showErrorToast(`Error loading comparison: ${error.message}`);
    }
}

// Create comparison charts
function createComparisonCharts(runs) {
    // Throughput chart
    const throughputCtx = document.getElementById('comparison-throughput-chart').getContext('2d');
    
    if (comparisonCharts['throughput']) {
        comparisonCharts['throughput'].destroy();
    }

    comparisonCharts['throughput'] = new Chart(throughputCtx, {
        type: 'line',
        data: {
            labels: runs.map((r, i) => `Run ${i + 1}`),
            datasets: [{
                label: 'Throughput (users/sec)',
                data: runs.map(r => r.metrics?.throughputUsersPerSec || 0),
                borderColor: '#0d6efd',
                backgroundColor: 'rgba(13, 110, 253, 0.1)',
                tension: 0.3
            }]
        },
        options: {
            responsive: true,
            plugins: {
                legend: { display: true }
            }
        }
    });

    // Time chart
    const timeCtx = document.getElementById('comparison-time-chart').getContext('2d');
    
    if (comparisonCharts['time']) {
        comparisonCharts['time'].destroy();
    }

    comparisonCharts['time'] = new Chart(timeCtx, {
        type: 'bar',
        data: {
            labels: runs.map((r, i) => `Run ${i + 1}`),
            datasets: [{
                label: 'Total Execution Time (ms)',
                data: runs.map(r => r.metrics?.totalExecutionTimeMs || 0),
                backgroundColor: '#198754'
            }]
        },
        options: {
            responsive: true,
            plugins: {
                legend: { display: false }
            }
        }
    });
}

// Show cleanup modal
function showCleanupModal() {
    const modal = new bootstrap.Modal(document.getElementById('cleanupModal'));
    modal.show();
}

// Perform cleanup
async function performCleanup() {
    const scenario = document.getElementById('cleanup-scenario').value;
    const retainBaseline = document.getElementById('retain-baseline').checked;

    try {
        const response = await fetch(`/api/perf-tests/cleanup?scenario=${scenario}&retainBaseline=${retainBaseline}`, {
            method: 'DELETE'
        });

        if (response.ok) {
            showSuccessToast('Cleanup completed successfully');
            bootstrap.Modal.getInstance(document.getElementById('cleanupModal')).hide();
        } else {
            showErrorToast('Cleanup failed');
        }
    } catch (error) {
        showErrorToast(`Error: ${error.message}`);
    }
}

// Update test progress from SignalR
function updateTestProgress(update) {
    const progress = (update.processedUsers / update.totalUsers) * 100;
    document.getElementById('test-progress-bar').style.width = progress + '%';
    document.getElementById('test-progress-text').textContent = Math.round(progress) + '%';
    document.getElementById('current-batch').textContent = update.currentBatch;
    document.getElementById('current-throughput').textContent = update.currentThroughputUsersPerSec.toFixed(0) + ' users/sec';
    document.getElementById('elapsed-time').textContent = (update.elapsedTimeMs / 1000).toFixed(0) + 's';
    document.getElementById('eta-time').textContent = (update.estimatedRemainingMs / 1000).toFixed(0) + 's';
}

// Toast notification helper
function showSuccessToast(message) {
    showToast(message, 'success');
}

function showErrorToast(message) {
    showToast(message, 'danger');
}

function showToast(message, type) {
    const toastHTML = `
        <div class="toast align-items-center text-white bg-${type}" role="alert">
            <div class="d-flex">
                <div class="toast-body">${message}</div>
                <button type="button" class="btn-close btn-close-white me-2 m-auto" data-bs-dismiss="toast"></button>
            </div>
        </div>
    `;

    const container = document.createElement('div');
    container.className = 'position-fixed bottom-0 end-0 p-3';
    container.innerHTML = toastHTML;
    document.body.appendChild(container);

    const toast = new bootstrap.Toast(container.querySelector('.toast'));
    toast.show();

    setTimeout(() => container.remove(), 5000);
}

// Event listeners
document.addEventListener('DOMContentLoaded', async () => {
    await initializeSignalR();

    // Concurrent changes slider update
    const concurrentCheckbox = document.getElementById('enable-concurrent');
    const concurrentOptions = document.getElementById('concurrent-options');
    const concurrentCount = document.getElementById('concurrent-count');
    const concurrentDisplay = document.getElementById('concurrent-display');

    concurrentCheckbox.addEventListener('change', () => {
        concurrentOptions.style.display = concurrentCheckbox.checked ? 'block' : 'none';
    });

    concurrentCount.addEventListener('input', () => {
        concurrentDisplay.textContent = concurrentCount.value;
    });

    // Compare limit slider
    const compareLimit = document.getElementById('compare-limit');
    const compareLimitDisplay = document.getElementById('compare-limit-display');
    compareLimit.addEventListener('input', () => {
        compareLimitDisplay.textContent = compareLimit.value;
    });
});
