// Permission Rules Management JavaScript

let currentEntityType = '';
let currentView = 'table';
let currentRules = [];
let conditionIndex = 0;

// Initialize on page load
document.addEventListener('DOMContentLoaded', () => {
    // Enable simulation options toggle
    document.getElementById('simulationMode')?.addEventListener('change', (e) => {
        document.getElementById('simulationOptions').style.display = e.target.checked ? 'block' : 'none';
    });
});

// Switch rule type and update UI visibility
function switchRuleType(type) {
    document.getElementById('ruleType').value = type;

    const basicModeSection = document.getElementById('basicModeSection');
    const dslModeSection = document.getElementById('dslModeSection');
    const dslModeWarning = document.getElementById('dslModeWarning');
    const basicModeWarning = document.getElementById('basicModeWarning');
    const conditionsTabLi = document.getElementById('conditionsTabLi');
    const policyTabLi = document.getElementById('policyTabLi');
    const ruleTypeHint = document.getElementById('ruleTypeHint');
    const conditionsTabWarning = document.getElementById('conditionsTabWarning');
    const basicModeConditionInfo = document.getElementById('basicModeConditionInfo');
    const addConditionBtn = document.getElementById('addConditionBtn');

    // Update hint text based on type
    if (type === 'basic') {
        ruleTypeHint.innerHTML = '<small><strong>Basic:</strong> Grant actions with optional conditions (time, IP, quotas, attributes).</small>';
    } else if (type === 'dsl') {
        ruleTypeHint.innerHTML = '<small><strong>DSL (Cedar):</strong> Define complex attribute-based access control rules. Fields like "Actions" and "Conditions" are ignored in DSL mode.</small>';
    }

    if (type === 'dsl') {
        // DSL Mode
        basicModeSection.style.display = 'none';
        dslModeSection.style.display = 'block';
        dslModeWarning.style.display = 'block';
        basicModeWarning.style.display = 'none';
        conditionsTabLi.style.display = 'none';
        policyTabLi.style.display = 'block';
        conditionsTabWarning.style.display = 'block';
        basicModeConditionInfo.style.display = 'none';

        // Switch to Policy DSL tab
        const policyTab = new bootstrap.Tab(document.querySelector('[data-bs-target="#policyTab"]'));
        policyTab.show();
    } else {
        // Basic Mode
        basicModeSection.style.display = 'block';
        dslModeSection.style.display = 'none';
        dslModeWarning.style.display = 'none';
        basicModeWarning.style.display = 'block';
        conditionsTabLi.style.display = 'block';
        policyTabLi.style.display = 'none';
        conditionsTabWarning.style.display = 'none';
        basicModeConditionInfo.style.display = 'block';
        addConditionBtn.disabled = false;

        // Switch to Conditions tab
        const conditionsTab = new bootstrap.Tab(document.querySelector('[data-bs-target="#conditionsTab"]'));
        conditionsTab.show();
    }
}

// Update sampling label
function updateSamplingLabel() {
    const value = document.getElementById('simulationSamplingRate').value;
    document.getElementById('samplingLabel').textContent = value + '%';
}

// Load rules for selected entity type
async function loadRules() {
    const select = document.getElementById('entityTypeSelect');
    currentEntityType = select.value;

    if (!currentEntityType) {
        document.getElementById('rulesSection').style.display = 'none';
        document.getElementById('addRuleBtn').disabled = true;
        document.getElementById('testBtn').disabled = true;
        return;
    }

    document.getElementById('addRuleBtn').disabled = false;
    document.getElementById('testBtn').disabled = false;
    document.getElementById('rulesSection').style.display = 'block';
    document.getElementById('loadingIndicator').style.display = 'block';
    document.getElementById('errorMessage').style.display = 'none';

    try {
        const response = await fetch(`/api/transformation-rules?entityType=${currentEntityType}&ruleType=Permission`);

        if (!response.ok) {
            throw new Error(`Failed to load rules: ${response.statusText}`);
        }

        currentRules = await response.json();
        displayRules();
    } catch (error) {
        console.error('Error loading rules:', error);
        document.getElementById('errorMessage').textContent = error.message;
        document.getElementById('errorMessage').style.display = 'block';
        document.getElementById('emptyState').style.display = 'none';
    } finally {
        document.getElementById('loadingIndicator').style.display = 'none';
    }
}

// Display rules in current view
function displayRules() {
    if (currentRules.length === 0) {
        document.getElementById('rulesTableView').style.display = 'none';
        document.getElementById('rulesCardView').style.display = 'none';
        document.getElementById('emptyState').style.display = 'block';
        return;
    }

    document.getElementById('emptyState').style.display = 'none';

    if (currentView === 'table') {
        displayTableView();
    } else {
        displayCardView();
    }
}

// Display table view
function displayTableView() {
    document.getElementById('rulesTableView').style.display = 'block';
    document.getElementById('rulesCardView').style.display = 'none';

    const tbody = document.getElementById('rulesTableBody');
    tbody.innerHTML = '';

    currentRules.forEach(rule => {
        const config = JSON.parse(rule.configuration);
        const row = document.createElement('tr');

        const conditionCount = config.conditions?.length || 0;
        const policyPreview = config.policyDsl ?
            config.policyDsl.substring(0, 50) + '...' :
            '<span class="text-muted">No policy defined</span>';

        row.innerHTML = `
            <td><span class="badge bg-secondary">${rule.priority}</span></td>
            <td><strong>${escapeHtml(rule.ruleName)}</strong></td>
            <td><small class="font-monospace">${policyPreview}</small></td>
            <td><span class="badge bg-info">${conditionCount} conditions</span></td>
            <td><span class="badge bg-primary">${config.combinationMode || 'DenyOverrides'}</span></td>
            <td>
                ${rule.isActive ?
                    '<span class="badge bg-success"><i class="bi bi-check-circle"></i> Active</span>' :
                    '<span class="badge bg-secondary"><i class="bi bi-x-circle"></i> Inactive</span>'}
            </td>
            <td>
                <div class="btn-group btn-group-sm">
                    <button class="btn btn-outline-primary" onclick="editRule(${rule.id})" title="Edit">
                        <i class="bi bi-pencil"></i>
                    </button>
                    <button class="btn btn-outline-danger" onclick="deleteRule(${rule.id}, '${escapeHtml(rule.ruleName)}')" title="Delete">
                        <i class="bi bi-trash"></i>
                    </button>
                </div>
            </td>
        `;
        tbody.appendChild(row);
    });
}

// Display card view
function displayCardView() {
    document.getElementById('rulesTableView').style.display = 'none';
    document.getElementById('rulesCardView').style.display = 'flex';

    const container = document.getElementById('rulesCardView');
    container.innerHTML = '';

    currentRules.forEach(rule => {
        const config = JSON.parse(rule.configuration);
        const card = document.createElement('div');
        card.className = 'col-md-6 col-lg-4';

        const conditionCount = config.conditions?.length || 0;
        const actionsText = config.actions?.join(', ') || 'No actions';

        card.innerHTML = `
            <div class="card h-100">
                <div class="card-header d-flex justify-content-between align-items-center">
                    <h6 class="mb-0">${escapeHtml(rule.ruleName)}</h6>
                    <span class="badge bg-secondary">${rule.priority}</span>
                </div>
                <div class="card-body">
                    <p class="mb-2"><strong>Actions:</strong> ${escapeHtml(actionsText)}</p>
                    <p class="mb-2"><strong>Mode:</strong> ${config.combinationMode || 'DenyOverrides'}</p>
                    <p class="mb-2"><strong>Conditions:</strong> ${conditionCount}</p>
                    ${config.policyDsl ?
                        `<details class="mt-2">
                            <summary class="text-primary" style="cursor: pointer;">View Policy</summary>
                            <pre class="bg-light p-2 rounded mt-2 small font-monospace">${escapeHtml(config.policyDsl)}</pre>
                        </details>` :
                        '<p class="text-muted small">No policy DSL defined</p>'}
                </div>
                <div class="card-footer d-flex justify-content-between align-items-center">
                    ${rule.isActive ?
                        '<span class="badge bg-success">Active</span>' :
                        '<span class="badge bg-secondary">Inactive</span>'}
                    <div class="btn-group btn-group-sm">
                        <button class="btn btn-outline-primary" onclick="editRule(${rule.id})">
                            <i class="bi bi-pencil"></i>
                        </button>
                        <button class="btn btn-outline-danger" onclick="deleteRule(${rule.id}, '${escapeHtml(rule.ruleName)}')">
                            <i class="bi bi-trash"></i>
                        </button>
                    </div>
                </div>
            </div>
        `;
        container.appendChild(card);
    });
}

// Toggle view
function toggleView(view) {
    currentView = view;

    document.getElementById('tableViewBtn').classList.toggle('active', view === 'table');
    document.getElementById('cardViewBtn').classList.toggle('active', view === 'cards');

    displayRules();
}

// Show create modal
function showCreateModal() {
    document.getElementById('ruleModalTitle').innerHTML = '<i class="bi bi-shield-plus"></i> Create Permission Rule';
    document.getElementById('ruleId').value = '';
    document.getElementById('ruleEntityType').value = currentEntityType;
    document.getElementById('ruleForm').reset();
    document.getElementById('policyDsl').value = '';
    document.getElementById('conditionsContainer').innerHTML = '';
    conditionIndex = 0;

    const modal = new bootstrap.Modal(document.getElementById('ruleModal'));
    modal.show();
}

// Edit rule
async function editRule(ruleId) {
    try {
        const response = await fetch(`/api/transformation-rules/${ruleId}`);
        if (!response.ok) throw new Error('Failed to load rule');

        const rule = await response.json();
        const config = JSON.parse(rule.configuration);

        document.getElementById('ruleModalTitle').innerHTML = '<i class="bi bi-pencil"></i> Edit Permission Rule';
        document.getElementById('ruleId').value = rule.id;
        document.getElementById('ruleEntityType').value = rule.entityType;
        document.getElementById('ruleName').value = rule.ruleName;
        document.getElementById('priority').value = rule.priority;
        document.getElementById('isActive').value = rule.isActive.toString();

        // Basic tab
        document.getElementById('actions').value = config.actions?.join(', ') || '';
        document.getElementById('resourceTypes').value = config.resourceTypes?.join(', ') || '';
        document.getElementById('combinationMode').value = config.combinationMode || 'DenyOverrides';
        document.getElementById('evaluationStrategy').value = config.evaluationStrategy || 'PreComputeOnChange';

        // Policy DSL tab
        document.getElementById('policyDsl').value = config.policyDsl || '';

        // Conditions tab
        document.getElementById('conditionsContainer').innerHTML = '';
        conditionIndex = 0;
        if (config.conditions) {
            config.conditions.forEach(condition => {
                addCondition(condition);
            });
        }

        // Advanced tab
        document.getElementById('simulationMode').checked = config.simulationMode || false;
        document.getElementById('simulationOptions').style.display = config.simulationMode ? 'block' : 'none';
        document.getElementById('simulationSamplingRate').value = (config.simulationSamplingRate * 100) || 10;
        updateSamplingLabel();

        const modal = new bootstrap.Modal(document.getElementById('ruleModal'));
        modal.show();
    } catch (error) {
        alert('Error loading rule: ' + error.message);
    }
}

// Save rule
async function saveRule() {
    const ruleId = document.getElementById('ruleId').value;
    const ruleName = document.getElementById('ruleName').value.trim();

    if (!ruleName) {
        alert('Rule name is required');
        return;
    }

    // Collect conditions
    const conditions = [];
    document.querySelectorAll('.condition-card').forEach(card => {
        const type = card.dataset.type;
        const conditionData = { type };

        if (type === 'Temporal') {
            conditionData.businessHours = {
                start: parseInt(card.querySelector('[name="businessHoursStart"]')?.value || '9'),
                end: parseInt(card.querySelector('[name="businessHoursEnd"]')?.value || '17'),
                timezone: card.querySelector('[name="timezone"]')?.value || 'UTC'
            };
        } else if (type === 'IpBased') {
            const cidrs = card.querySelector('[name="allowedCidrs"]')?.value || '';
            conditionData.allowedCidrs = cidrs.split(',').map(s => s.trim()).filter(s => s);
            conditionData.blockVpn = card.querySelector('[name="blockVpn"]')?.checked || false;
        } else if (type === 'Quota') {
            conditionData.metric = card.querySelector('[name="quotaMetric"]')?.value || 'requests';
            conditionData.maxPerWindow = parseInt(card.querySelector('[name="maxPerWindow"]')?.value || '1000');
            conditionData.windowMinutes = parseInt(card.querySelector('[name="windowMinutes"]')?.value || '60');
        } else if (type === 'Attribute') {
            conditionData.expression = card.querySelector('[name="expression"]')?.value || '';
        }

        conditions.push(conditionData);
    });

    const configuration = {
        outputField: 'EffectivePermissions',
        actions: document.getElementById('actions').value.split(',').map(s => s.trim()).filter(s => s),
        resourceTypes: document.getElementById('resourceTypes').value.split(',').map(s => s.trim()).filter(s => s),
        policyDsl: document.getElementById('policyDsl').value.trim(),
        evaluationStrategy: document.getElementById('evaluationStrategy').value,
        combinationMode: document.getElementById('combinationMode').value,
        conditions: conditions,
        simulationMode: document.getElementById('simulationMode').checked,
        simulationSamplingRate: parseInt(document.getElementById('simulationSamplingRate').value) / 100
    };

    const rule = {
        ruleName: ruleName,
        entityType: currentEntityType,
        ruleType: 'Permission',
        priority: parseInt(document.getElementById('priority').value),
        isActive: document.getElementById('isActive').value === 'true',
        configuration: JSON.stringify(configuration)
    };

    try {
        const url = ruleId ? `/api/transformation-rules/${ruleId}` : '/api/transformation-rules';
        const method = ruleId ? 'PUT' : 'POST';

        const response = await fetch(url, {
            method: method,
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(rule)
        });

        if (!response.ok) {
            throw new Error(`Failed to save rule: ${response.statusText}`);
        }

        bootstrap.Modal.getInstance(document.getElementById('ruleModal')).hide();
        await loadRules();
    } catch (error) {
        alert('Error saving rule: ' + error.message);
    }
}

// Delete rule
async function deleteRule(ruleId, ruleName) {
    if (!confirm(`Are you sure you want to delete the rule "${ruleName}"?`)) {
        return;
    }

    try {
        const response = await fetch(`/api/transformation-rules/${ruleId}`, {
            method: 'DELETE'
        });

        if (!response.ok) {
            throw new Error(`Failed to delete rule: ${response.statusText}`);
        }

        await loadRules();
    } catch (error) {
        alert('Error deleting rule: ' + error.message);
    }
}

// Add condition
function addCondition(existingCondition = null, selectedType = null) {
    const container = document.getElementById('conditionsContainer');
    const index = conditionIndex++;

    const conditionType = selectedType || existingCondition?.type || 'Temporal';

    const conditionCard = document.createElement('div');
    conditionCard.className = `card mb-3 condition-card ${conditionType.toLowerCase()}`;
    conditionCard.dataset.type = conditionType;
    conditionCard.dataset.index = index;

    let conditionContent = '';

    if (conditionType === 'Temporal') {
        conditionContent = `
            <div class="row">
                <div class="col-md-4 mb-2">
                    <label class="form-label">Start Hour</label>
                    <input type="number" class="form-control" name="businessHoursStart"
                           value="${existingCondition?.businessHours?.start || 9}" min="0" max="23">
                </div>
                <div class="col-md-4 mb-2">
                    <label class="form-label">End Hour</label>
                    <input type="number" class="form-control" name="businessHoursEnd"
                           value="${existingCondition?.businessHours?.end || 17}" min="0" max="23">
                </div>
                <div class="col-md-4 mb-2">
                    <label class="form-label">Timezone</label>
                    <input type="text" class="form-control" name="timezone"
                           value="${existingCondition?.businessHours?.timezone || 'UTC'}"
                           placeholder="America/Los_Angeles">
                </div>
            </div>
        `;
    } else if (conditionType === 'IpBased') {
        conditionContent = `
            <div class="mb-2">
                <label class="form-label">Allowed CIDRs (comma-separated)</label>
                <input type="text" class="form-control" name="allowedCidrs"
                       value="${existingCondition?.allowedCidrs?.join(', ') || '10.0.0.0/8'}"
                       placeholder="10.0.0.0/8, 192.168.0.0/16">
            </div>
            <div class="form-check">
                <input class="form-check-input" type="checkbox" name="blockVpn"
                       ${existingCondition?.blockVpn ? 'checked' : ''}>
                <label class="form-check-label">Block VPN connections</label>
            </div>
        `;
    } else if (conditionType === 'Quota') {
        conditionContent = `
            <div class="row">
                <div class="col-md-4 mb-2">
                    <label class="form-label">Metric</label>
                    <input type="text" class="form-control" name="quotaMetric"
                           value="${existingCondition?.metric || 'requests'}"
                           placeholder="requests, api_calls">
                </div>
                <div class="col-md-4 mb-2">
                    <label class="form-label">Max Per Window</label>
                    <input type="number" class="form-control" name="maxPerWindow"
                           value="${existingCondition?.maxPerWindow || 1000}" min="1">
                </div>
                <div class="col-md-4 mb-2">
                    <label class="form-label">Window (minutes)</label>
                    <input type="number" class="form-control" name="windowMinutes"
                           value="${existingCondition?.windowMinutes || 60}" min="1">
                </div>
            </div>
        `;
    } else if (conditionType === 'Attribute') {
        conditionContent = `
            <div class="mb-2">
                <label class="form-label">Expression</label>
                <input type="text" class="form-control font-monospace" name="expression"
                       value="${existingCondition?.expression || 'principal.clearance >= resource.classification'}"
                       placeholder="principal.department == resource.owner_dept">
                <small class="text-muted">ABAC expression using principal, resource, and context attributes</small>
            </div>
        `;
    }

    conditionCard.innerHTML = `
        <div class="card-header d-flex justify-content-between align-items-center">
            <div>
                <i class="bi ${getConditionIcon(conditionType)}"></i>
                <strong>${conditionType} Condition</strong>
            </div>
            <button type="button" class="btn btn-sm btn-outline-danger" onclick="removeCondition(${index})">
                <i class="bi bi-x"></i>
            </button>
        </div>
        <div class="card-body">
            ${conditionContent}
        </div>
    `;

    container.appendChild(conditionCard);
}

// Remove condition
function removeCondition(index) {
    const card = document.querySelector(`.condition-card[data-index="${index}"]`);
    if (card) {
        card.remove();
    }
}

// Get condition icon
function getConditionIcon(type) {
    const icons = {
        'Temporal': 'bi-clock',
        'IpBased': 'bi-geo-alt',
        'Quota': 'bi-speedometer2',
        'Attribute': 'bi-diagram-3'
    };
    return icons[type] || 'bi-circle';
}

// Validate policy DSL
async function validatePolicy() {
    const policyDsl = document.getElementById('policyDsl').value.trim();
    const resultDiv = document.getElementById('policyValidation');

    if (!policyDsl) {
        resultDiv.innerHTML = '<div class="alert alert-warning">No policy to validate</div>';
        return;
    }

    try {
        const response = await fetch('/api/transformation-rules/validate-policy', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ policyDsl })
        });

        const result = await response.json();

        if (result.isValid) {
            resultDiv.innerHTML = '<div class="alert alert-success"><i class="bi bi-check-circle"></i> Policy syntax is valid</div>';
        } else {
            const errors = result.errors.map(e => `<li>${escapeHtml(e)}</li>`).join('');
            resultDiv.innerHTML = `<div class="alert alert-danger"><strong>Validation Errors:</strong><ul>${errors}</ul></div>`;
        }
    } catch (error) {
        resultDiv.innerHTML = `<div class="alert alert-danger">Error validating policy: ${escapeHtml(error.message)}</div>`;
    }
}

// Show policy help modal
function showPolicyHelp() {
    const modal = new bootstrap.Modal(document.getElementById('policyHelpModal'));
    modal.show();
}

// Insert policy template
function insertPolicyTemplate(templateName) {
    const templates = {
        departmentAccess: `permit(
  principal is User && principal.department in ["Engineering", "Security"],
  action in ["read", "write"],
  resource is Application
) when {
  context.time.hour >= 9 && context.time.hour <= 17
}`,
        ownerOnly: `permit(
  principal is User,
  action in ["read", "write", "delete"],
  resource is Document && resource.owner == principal.id
)`,
        classification: `permit(
  principal is User && principal.clearance >= 3,
  action in ["read"],
  resource is Document && resource.classification <= principal.clearance
) when {
  context.ip in subnet("10.0.0.0/8")
}`
    };

    const template = templates[templateName];
    if (template) {
        document.getElementById('policyDsl').value = template;
    }
}

// Show test modal
function showTestModal() {
    const modal = new bootstrap.Modal(document.getElementById('testModal'));
    modal.show();
}

// Run test
async function runTest() {
    try {
        const principal = JSON.parse(document.getElementById('testPrincipal').value);
        const resource = JSON.parse(document.getElementById('testResource').value);
        const action = document.getElementById('testAction').value;
        const ipAddress = document.getElementById('testIpAddress').value;
        const timestamp = document.getElementById('testTimestamp').value;

        const context = {
            principal,
            resource,
            action,
            ipAddress,
            timestamp: timestamp || new Date().toISOString()
        };

        const response = await fetch(`/api/transformation-rules/test?entityType=${currentEntityType}`, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify(context)
        });

        const result = await response.json();
        displayTestResults(result);
    } catch (error) {
        document.getElementById('testResultsContent').innerHTML =
            `<div class="alert alert-danger">Error: ${escapeHtml(error.message)}</div>`;
        document.getElementById('testResults').style.display = 'block';
    }
}

// Display test results
function displayTestResults(result) {
    const effectIcon = result.effect === 'Allow' ?
        '<i class="bi bi-check-circle-fill text-success"></i>' :
        '<i class="bi bi-x-circle-fill text-danger"></i>';

    const appliedRules = result.appliedRuleNames?.join(', ') || 'None';
    const permissions = result.effectivePermissions?.join(', ') || 'None';

    const html = `
        <div class="card">
            <div class="card-body">
                <h5>${effectIcon} ${result.effect}</h5>
                <p><strong>Reason:</strong> ${escapeHtml(result.reason)}</p>
                <p><strong>Applied Rules:</strong> ${escapeHtml(appliedRules)}</p>
                <p><strong>Effective Permissions:</strong> ${escapeHtml(permissions)}</p>
                ${result.evaluationTimeMs ? `<p class="text-muted small">Evaluated in ${result.evaluationTimeMs}ms</p>` : ''}
            </div>
        </div>
    `;

    document.getElementById('testResultsContent').innerHTML = html;
    document.getElementById('testResults').style.display = 'block';
}

// Show import/export modal
function showImportExportModal() {
    const modal = new bootstrap.Modal(document.getElementById('importExportModal'));
    modal.show();
}

// Export rules
async function exportRules() {
    const entityType = document.getElementById('exportEntityType').value;
    const format = document.querySelector('input[name="exportFormat"]:checked').value;
    const includeInactive = document.getElementById('exportIncludeInactive').checked;

    try {
        const params = new URLSearchParams({
            entityType: entityType || '',
            ruleType: 'Permission',
            format,
            includeInactive
        });

        const response = await fetch(`/api/transformation-rules/export?${params}`);
        if (!response.ok) throw new Error('Export failed');

        const content = await response.text();

        // Download file
        const blob = new Blob([content], { type: format === 'yaml' ? 'text/yaml' : 'application/json' });
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = `permission-rules-${entityType || 'all'}.${format}`;
        a.click();
        URL.revokeObjectURL(url);

        // Show preview
        document.getElementById('exportContent').textContent = content;
        document.getElementById('exportPreview').style.display = 'block';
    } catch (error) {
        alert('Error exporting rules: ' + error.message);
    }
}

// Copy export to clipboard
async function copyExportToClipboard() {
    const content = document.getElementById('exportContent').textContent;
    if (!content) {
        alert('No content to copy. Please export first.');
        return;
    }

    try {
        await navigator.clipboard.writeText(content);
        alert('Copied to clipboard!');
    } catch (error) {
        alert('Failed to copy to clipboard: ' + error.message);
    }
}

// Handle file drop
function handleDrop(event) {
    event.preventDefault();
    event.stopPropagation();
    document.getElementById('dropZone').classList.remove('drag-over');

    const files = event.dataTransfer.files;
    if (files.length > 0) {
        handleFile(files[0]);
    }
}

function handleDragOver(event) {
    event.preventDefault();
    event.stopPropagation();
    document.getElementById('dropZone').classList.add('drag-over');
}

function handleDragLeave(event) {
    event.preventDefault();
    event.stopPropagation();
    document.getElementById('dropZone').classList.remove('drag-over');
}

function handleFileSelect(event) {
    const files = event.target.files;
    if (files.length > 0) {
        handleFile(files[0]);
    }
}

function handleFile(file) {
    const reader = new FileReader();
    reader.onload = (e) => {
        document.getElementById('importContent').value = e.target.result;
    };
    reader.readAsText(file);
}

// Preview import
async function previewImport() {
    const content = document.getElementById('importContent').value.trim();
    if (!content) {
        alert('Please provide content to import');
        return;
    }

    const format = content.startsWith('{') ? 'Json' : 'Yaml';
    const mode = document.getElementById('importMode').value;
    const onConflict = document.getElementById('importOnConflict').value;

    try {
        const response = await fetch('/api/transformation-rules/import/preview', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                content,
                format,
                options: {
                    mode,
                    onConflict,
                    targetEntityType: currentEntityType,
                    dryRun: true
                }
            })
        });

        const result = await response.json();
        displayImportPreview(result);
    } catch (error) {
        alert('Error previewing import: ' + error.message);
    }
}

// Display import preview
function displayImportPreview(result) {
    const previewDiv = document.getElementById('importPreview');

    if (!result.success) {
        const errors = result.errors.map(e => `<li>${escapeHtml(e)}</li>`).join('');
        previewDiv.innerHTML = `<div class="alert alert-danger"><strong>Errors:</strong><ul>${errors}</ul></div>`;
        previewDiv.style.display = 'block';
        return;
    }

    const changes = result.changes.map(c => {
        const icon = {
            'Create': '<i class="bi bi-plus-circle text-success"></i>',
            'Update': '<i class="bi bi-pencil text-warning"></i>',
            'Skip': '<i class="bi bi-skip-forward text-secondary"></i>',
            'Conflict': '<i class="bi bi-exclamation-triangle text-danger"></i>'
        }[c.action] || '';

        return `<li>${icon} ${escapeHtml(c.ruleName)} - ${c.action}</li>`;
    }).join('');

    previewDiv.innerHTML = `
        <div class="card">
            <div class="card-body">
                <h6>Import Summary</h6>
                <ul class="mb-0">
                    <li>To Create: ${result.summary.toCreate}</li>
                    <li>To Update: ${result.summary.toUpdate}</li>
                    <li>To Skip: ${result.summary.toSkip}</li>
                    <li>Conflicts: ${result.summary.conflicts}</li>
                </ul>
                <hr>
                <h6>Changes</h6>
                <ul>${changes}</ul>
            </div>
        </div>
    `;
    previewDiv.style.display = 'block';
}

// Execute import
async function executeImport() {
    const content = document.getElementById('importContent').value.trim();
    if (!content) {
        alert('Please provide content to import');
        return;
    }

    const format = content.startsWith('{') ? 'Json' : 'Yaml';
    const mode = document.getElementById('importMode').value;
    const onConflict = document.getElementById('importOnConflict').value;
    const activateImmediately = document.getElementById('importActivate').checked;

    if (!confirm('Are you sure you want to import these rules?')) {
        return;
    }

    try {
        const response = await fetch('/api/transformation-rules/import', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({
                content,
                format,
                options: {
                    mode,
                    onConflict,
                    targetEntityType: currentEntityType,
                    activateImmediately,
                    dryRun: false
                }
            })
        });

        const result = await response.json();

        if (result.success) {
            alert(`Import successful! Created: ${result.summary.created}, Updated: ${result.summary.updated}`);
            bootstrap.Modal.getInstance(document.getElementById('importExportModal')).hide();
            await loadRules();
        } else {
            const errors = result.errors.join('\n');
            alert('Import failed:\n' + errors);
        }
    } catch (error) {
        alert('Error importing rules: ' + error.message);
    }
}

// Validate and preview rule
function validateAndPreview() {
    const ruleName = document.getElementById('ruleName').value.trim();
    if (!ruleName) {
        alert('Please provide a rule name');
        return;
    }

    alert('Preview functionality - shows how the rule would be evaluated against sample data');
}

// Show version history
function showVersionHistory() {
    alert('Version history functionality - shows all previous versions of this rule');
}

// Show modal to select condition type
function showSelectConditionTypeModal() {
    const modal = new bootstrap.Modal(document.getElementById('selectConditionTypeModal'));
    modal.show();
}

// Proceed with adding condition of specified type
function proceedAddCondition(conditionType) {
    addCondition(null, conditionType);
}

// Utility: Escape HTML
function escapeHtml(text) {
    const div = document.createElement('div');
    div.textContent = text;
    return div.innerHTML;
}
