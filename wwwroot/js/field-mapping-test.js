// Field Mapping Dry Run Test JavaScript

document.addEventListener('DOMContentLoaded', function() {
    const testForm = document.getElementById('testForm');
    const userSearch = document.getElementById('userSearch');
    const selectedUserId = document.getElementById('selectedUserId');
    const userSearchResults = document.getElementById('userSearchResults');
    const selectedUserDisplay = document.getElementById('selectedUserDisplay');
    const clearUserSelection = document.getElementById('clearUserSelection');
    const schemaSelect = document.getElementById('schemaSelect');
    const activeOnlyCheck = document.getElementById('activeOnlyCheck');
    const runTestBtn = document.getElementById('runTestBtn');
    const loadingIndicator = document.getElementById('loadingIndicator');
    const errorDisplay = document.getElementById('errorDisplay');
    const resultsSection = document.getElementById('resultsSection');

    let searchTimeout = null;
    let selectedUser = null;

    // User search functionality
    userSearch.addEventListener('input', function() {
        const searchTerm = this.value.trim();
        
        clearTimeout(searchTimeout);
        
        if (searchTerm.length < 2) {
            userSearchResults.style.display = 'none';
            return;
        }

        searchTimeout = setTimeout(() => searchUsers(searchTerm), 300);
    });

    async function searchUsers(searchTerm) {
        try {
            const response = await fetch(`/api/users/search?search=${encodeURIComponent(searchTerm)}&limit=20`);
            
            if (!response.ok) {
                throw new Error('Failed to search users');
            }

            const users = await response.json();
            displaySearchResults(users);
        } catch (error) {
            console.error('Error searching users:', error);
            userSearchResults.innerHTML = '<div class="list-group-item text-danger">Error searching users</div>';
            userSearchResults.style.display = 'block';
        }
    }

    function displaySearchResults(users) {
        if (users.length === 0) {
            userSearchResults.innerHTML = '<div class="list-group-item text-muted">No users found</div>';
            userSearchResults.style.display = 'block';
            return;
        }

        userSearchResults.innerHTML = users.map(user => `
            <a href="#" class="list-group-item list-group-item-action" data-user='${JSON.stringify(user)}'>
                <div class="d-flex justify-content-between align-items-start">
                    <div>
                        <strong>${escapeHtml(user.firstName)} ${escapeHtml(user.lastName)}</strong>
                        <br>
                        <small class="text-muted">${escapeHtml(user.email || '')}</small>
                    </div>
                    <div class="text-end">
                        <span class="badge ${user.isActive ? 'bg-success' : 'bg-secondary'}">${user.isActive ? 'Active' : 'Inactive'}</span>
                        <br>
                        <small class="text-muted">${user.roleCount} role(s)</small>
                    </div>
                </div>
                ${user.department || user.jobTitle ? `<small class="text-muted">${[user.department, user.jobTitle].filter(x => x).join(' • ')}</small>` : ''}
            </a>
        `).join('');
        
        userSearchResults.style.display = 'block';

        // Add click handlers
        userSearchResults.querySelectorAll('.list-group-item').forEach(item => {
            item.addEventListener('click', function(e) {
                e.preventDefault();
                const user = JSON.parse(this.dataset.user);
                selectUser(user);
            });
        });
    }

    function selectUser(user) {
        selectedUser = user;
        selectedUserId.value = user.id;
        userSearch.value = '';
        userSearchResults.style.display = 'none';
        
        document.getElementById('selectedUserName').textContent = `${user.firstName} ${user.lastName}`;
        document.getElementById('selectedUserDetails').innerHTML = `
            <i class="bi bi-envelope"></i> ${escapeHtml(user.email || 'N/A')}<br>
            <i class="bi bi-building"></i> ${escapeHtml(user.department || 'N/A')} • ${escapeHtml(user.jobTitle || 'N/A')}<br>
            <i class="bi bi-shield-check"></i> ${user.roles.map(r => `<span class="badge bg-primary">${escapeHtml(r)}</span>`).join(' ')}
        `;
        
        selectedUserDisplay.style.display = 'block';
    }

    clearUserSelection.addEventListener('click', function() {
        selectedUser = null;
        selectedUserId.value = '';
        selectedUserDisplay.style.display = 'none';
        userSearch.focus();
    });

    // Hide search results when clicking outside
    document.addEventListener('click', function(e) {
        if (!userSearch.contains(e.target) && !userSearchResults.contains(e.target)) {
            userSearchResults.style.display = 'none';
        }
    });

    // Form submission handler
    testForm.addEventListener('submit', async function(e) {
        e.preventDefault();
        
        const userId = parseInt(selectedUserId.value);
        const targetSchemaSubject = schemaSelect.value;
        const activeOnly = activeOnlyCheck.checked;

        if (!userId) {
            showError('Please search and select a user');
            return;
        }

        await runDryRunTest(userId, targetSchemaSubject, activeOnly);
    });

    async function runDryRunTest(userId, targetSchemaSubject, activeOnly) {
        // Hide previous results and errors
        resultsSection.style.display = 'none';
        errorDisplay.style.display = 'none';
        loadingIndicator.style.display = 'block';
        runTestBtn.disabled = true;

        try {
            const response = await fetch('/FieldMappingTest/Preview', {
                method: 'POST',
                headers: {
                    'Content-Type': 'application/json',
                },
                body: JSON.stringify({
                    userId: userId,
                    targetSchemaSubject: targetSchemaSubject,
                    activeOnly: activeOnly
                })
            });

            if (!response.ok) {
                const errorData = await response.json();
                throw new Error(errorData.error || `HTTP error! status: ${response.status}`);
            }

            const result = await response.json();
            displayResults(result);

        } catch (error) {
            showError(error.message);
        } finally {
            loadingIndicator.style.display = 'none';
            runTestBtn.disabled = false;
        }
    }

    function displayResults(result) {
        // Display user context
        document.getElementById('userIdDisplay').textContent = result.user.id;
        document.getElementById('userNameDisplay').textContent = result.user.fullName;
        document.getElementById('userEmailDisplay').textContent = result.user.email;
        document.getElementById('userDepartmentDisplay').textContent = result.user.department || 'N/A';
        document.getElementById('userJobTitleDisplay').textContent = result.user.jobTitle || 'N/A';
        
        const statusBadge = result.user.isActive 
            ? '<span class="badge bg-success">Active</span>' 
            : '<span class="badge bg-danger">Inactive</span>';
        document.getElementById('userStatusDisplay').innerHTML = statusBadge;
        
        const rolesBadges = result.user.roles.map(role => 
            `<span class="badge bg-primary me-1">${role}</span>`
        ).join('');
        document.getElementById('userRolesDisplay').innerHTML = rolesBadges || '<span class="text-muted">No roles</span>';

        // Display evaluation context
        document.getElementById('principalIdDisplay').textContent = result.context.principalId;
        document.getElementById('principalTypeDisplay').textContent = result.context.principalType;
        
        const roleNamesBadges = result.context.roleNames.map(role => 
            `<span class="badge bg-info me-1">${role}</span>`
        ).join('');
        document.getElementById('roleNamesDisplay').innerHTML = roleNamesBadges;
        document.getElementById('contextAttributesDisplay').textContent = JSON.stringify(result.context.attributes, null, 2);

        // Display summary
        document.getElementById('totalMappingsDisplay').textContent = result.summary.totalMappings;
        document.getElementById('directMappingsDisplay').textContent = result.summary.directMappings;
        document.getElementById('calculatedMappingsDisplay').textContent = result.summary.calculatedMappings;
        document.getElementById('sourceFieldsDisplay').textContent = result.summary.sourceFieldCount;
        document.getElementById('transformedFieldsDisplay').textContent = result.summary.transformedFieldCount;
        document.getElementById('newFieldsDisplay').textContent = result.summary.newFieldsAdded.length;

        // Display new fields list
        const newFieldsList = document.getElementById('newFieldsList');
        if (result.summary.newFieldsAdded.length > 0) {
            const badges = result.summary.newFieldsAdded.map(field => 
                `<span class="badge bg-success me-1 mb-1">${field}</span>`
            ).join('');
            newFieldsList.innerHTML = `<div class="alert alert-success mb-0"><strong>New Fields Added:</strong> ${badges}</div>`;
        } else {
            newFieldsList.innerHTML = '';
        }

        // Display mapping details
        const tbody = document.querySelector('#mappingDetailsTable tbody');
        tbody.innerHTML = '';
        
        result.mappingDetails.forEach(detail => {
            const row = document.createElement('tr');
            
            const typeBadge = detail.mappingType === 'calculated' 
                ? '<span class="badge bg-warning">Calculated</span>'
                : detail.mappingType === 'direct'
                ? '<span class="badge bg-info">Direct</span>'
                : detail.mappingType === 'lookup'
                ? '<span class="badge bg-success">Lookup</span>'
                : detail.mappingType === 'rule'
                ? '<span class="badge bg-primary">Rule</span>'
                : '<span class="badge bg-secondary">Other</span>';
            
            const sourceFieldCell = detail.sourceField 
                ? `<code class="small">${escapeHtml(detail.sourceField)}</code>`
                : '<span class="text-muted">—</span>';
            
            const sourceValueCell = detail.sourceValue !== null && detail.sourceValue !== undefined
                ? `<span class="text-primary">${escapeHtml(detail.sourceValue)}</span>`
                : '<span class="text-muted">—</span>';
            
            const expressionCell = detail.expression 
                ? `<code class="small">${escapeHtml(truncate(detail.expression, 100))}</code>`
                : '<span class="text-muted">N/A</span>';
            
            const calculatedValueCell = detail.calculatedValue !== null && detail.calculatedValue !== undefined
                ? `<strong class="text-success">${escapeHtml(detail.calculatedValue)}</strong>`
                : '<span class="text-muted">null</span>';
            
            row.innerHTML = `
                <td>${detail.mappingId}</td>
                <td>${sourceFieldCell}</td>
                <td>${sourceValueCell}</td>
                <td><code>${escapeHtml(detail.targetField)}</code></td>
                <td>${typeBadge}</td>
                <td>${expressionCell}</td>
                <td>${calculatedValueCell}</td>
                <td><small class="text-muted">${detail.evaluationNotes || ''}</small></td>
            `;
            
            tbody.appendChild(row);
        });

        // Display source and transformed data
        document.getElementById('sourceDataDisplay').textContent = JSON.stringify(result.sourceData, null, 2);
        document.getElementById('transformedDataDisplay').textContent = JSON.stringify(result.transformedData, null, 2);

        // Highlight differences
        highlightDataDifferences(result.sourceData, result.transformedData);

        // Show results section
        resultsSection.style.display = 'block';

        // Scroll to results
        resultsSection.scrollIntoView({ behavior: 'smooth', block: 'start' });
    }

    function highlightDataDifferences(sourceData, transformedData) {
        const transformedDisplay = document.getElementById('transformedDataDisplay');
        let html = JSON.stringify(transformedData, null, 2);
        
        // Highlight new fields
        Object.keys(transformedData).forEach(key => {
            if (!sourceData.hasOwnProperty(key)) {
                const regex = new RegExp(`("${key}".*?)(?=,|\\n|\\})`, 'g');
                html = html.replace(regex, '<span style="background-color: #d4edda;">$1</span>');
            }
        });
        
        transformedDisplay.innerHTML = html;
    }

    function showError(message) {
        document.getElementById('errorMessage').textContent = message;
        errorDisplay.style.display = 'block';
        errorDisplay.scrollIntoView({ behavior: 'smooth', block: 'center' });
    }

    function escapeHtml(text) {
        const div = document.createElement('div');
        div.textContent = text;
        return div.innerHTML;
    }

    function truncate(text, maxLength) {
        if (text.length <= maxLength) return text;
        return text.substring(0, maxLength) + '...';
    }
});
