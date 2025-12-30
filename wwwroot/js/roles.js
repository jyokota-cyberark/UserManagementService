// Global variables
let currentRoleId = null;
let allPermissions = [];
let selectedPermissions = [];
let roleModal, createRoleModal, deleteModal;
let currentUserPermissions = []; // Will hold user's permission names
let isCurrentUserAdministrator = false; // Will hold admin status

// Initialize on page load
document.addEventListener('DOMContentLoaded', function () {
    roleModal = new bootstrap.Modal(document.getElementById('roleModal'));
    createRoleModal = new bootstrap.Modal(document.getElementById('createRoleModal'));
    deleteModal = new bootstrap.Modal(document.getElementById('deleteConfirmModal'));

    loadRoles();
    loadPermissions();
    loadAllUsers();
    checkUserPermissions();
    
    // Search functionality
    document.getElementById('roleSearch').addEventListener('keypress', function (e) {
        if (e.key === 'Enter') loadRoles();
    });
});

// Check user permissions
async function checkUserPermissions() {
    try {
        const response = await fetch('/api/users/me/permissions');
        if (response.ok) {
            const data = await response.json();
            currentUserPermissions = (data.permissions || []).map(p => p.permissionName);
            isCurrentUserAdministrator = data.isAdministrator || false;
            console.log('User permissions loaded. IsAdmin:', isCurrentUserAdministrator, 'Permissions:', currentUserPermissions.length);
        }
    } catch (error) {
        console.error('Error loading user permissions:', error);
    }
}

// Check if user has a specific permission or is administrator
function hasPermission(permissionName) {
    // Administrators have all permissions implicitly
    if (isCurrentUserAdministrator) {
        return true;
    }
    return currentUserPermissions.includes(permissionName);
}

// Load all roles
async function loadRoles() {
    try {
        const search = document.getElementById('roleSearch')?.value || '';
        const response = await fetch('/api/roles' + (search ? `?search=${encodeURIComponent(search)}` : ''));
        
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        const roles = await response.json();
        displayRoles(roles);
    } catch (error) {
        console.error('Error loading roles:', error);
        showAlert('Error loading roles: ' + error.message, 'danger');
    }
}

// Display roles in table
function displayRoles(roles) {
    const tbody = document.getElementById('rolesTableBody');
    
    if (roles.length === 0) {
        tbody.innerHTML = `
            <tr>
                <td colspan="6" class="text-center text-muted py-4">
                    <i class="bi bi-inbox"></i> No roles found
                </td>
            </tr>
        `;
        return;
    }

    tbody.innerHTML = roles.map(role => `
        <tr>
            <td>
                <strong>${escapeHtml(role.roleName)}</strong>
            </td>
            <td>
                ${escapeHtml(role.displayName || '')}
            </td>
            <td>
                <span class="text-muted">${escapeHtml(role.description || '—')}</span>
            </td>
            <td>
                <span class="badge bg-info">${role.memberCount || 0}</span>
            </td>
            <td>
                ${role.isSystemRole 
                    ? '<span class="badge bg-secondary">System</span>' 
                    : '<span class="badge bg-primary">Custom</span>'}
            </td>
            <td>
                <div class="btn-group btn-group-sm" role="group">
                    <button type="button" class="btn btn-outline-primary" onclick="editRole(${role.id})" title="Edit">
                        <i class="bi bi-pencil"></i>
                    </button>
                    <button type="button" class="btn btn-outline-info" onclick="viewRoleDetails(${role.id})" title="View Details">
                        <i class="bi bi-eye"></i>
                    </button>
                    ${!role.isSystemRole ? `
                        <button type="button" class="btn btn-outline-danger" onclick="deleteRole(${role.id}, '${escapeHtml(role.roleName)}')" title="Delete">
                            <i class="bi bi-trash"></i>
                        </button>
                    ` : ''}
                </div>
            </td>
        </tr>
    `).join('');
}

// Load all permissions
async function loadPermissions() {
    try {
        const response = await fetch('/api/permissions');
        
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        allPermissions = await response.json();
    } catch (error) {
        console.error('Error loading permissions:', error);
    }
}

// Load all users for adding members
async function loadAllUsers() {
    try {
        const response = await fetch('/api/users');
        
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        const users = await response.json();
        const userSelect = document.getElementById('userSelect');
        
        const optionsHtml = users.map(user => `
            <option value="${user.id}">${escapeHtml(user.fullName || user.email)}</option>
        `).join('');

        if (userSelect) {
            userSelect.innerHTML = '<option value="">Select a user...</option>' + optionsHtml;
        }
    } catch (error) {
        console.error('Error loading users:', error);
    }
}

// Load all roles for adding as members
async function loadAllRoles() {
    try {
        const response = await fetch('/api/roles');
        
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        const roles = await response.json();
        const roleSelect = document.getElementById('roleSelect');
        const currentRoleId = document.getElementById('roleId').value;
        
        // Filter out the current role and system roles
        const availableRoles = roles.filter(r => 
            r.id.toString() !== currentRoleId && !r.isSystemRole
        );
        
        const optionsHtml = availableRoles.map(role => `
            <option value="${role.id}">${escapeHtml(role.displayName || role.roleName)}</option>
        `).join('');

        if (roleSelect) {
            roleSelect.innerHTML = '<option value="">Select a role...</option>' + optionsHtml;
        }
    } catch (error) {
        console.error('Error loading roles:', error);
    }
}

// Show create role modal
function showCreateRoleModal() {
    currentRoleId = null;
    document.getElementById('createRoleName').value = '';
    document.getElementById('createDisplayName').value = '';
    document.getElementById('createDescription').value = '';
    selectedPermissions = [];
    displayCreatePermissionCheckboxes([]);
    createRoleModal.show();
}

// Display permission checkboxes in CREATE modal
function displayCreatePermissionCheckboxes(rolePermissionIds = []) {
    const container = document.getElementById('createPermissionsContainer');
    
    if (allPermissions.length === 0) {
        container.innerHTML = `
            <div class="alert alert-info m-3">
                <i class="bi bi-info-circle"></i> No permissions available
            </div>
        `;
        return;
    }

    const groupedByCategory = {};
    allPermissions.forEach(perm => {
        if (!groupedByCategory[perm.category]) {
            groupedByCategory[perm.category] = [];
        }
        groupedByCategory[perm.category].push(perm);
    });

    let html = '';
    Object.keys(groupedByCategory).forEach(category => {
        html += `
            <div class="card-header bg-light">
                <strong>${escapeHtml(category)}</strong>
            </div>
        `;
        
        groupedByCategory[category].forEach(perm => {
            const isSelected = rolePermissionIds.includes(perm.id);
            html += `
                <div class="card-body border-bottom py-2">
                    <div class="form-check">
                        <input class="form-check-input create-permission-checkbox" type="checkbox" 
                               id="create_perm_${perm.id}" value="${perm.id}" ${isSelected ? 'checked' : ''}
                               onchange="updateCreateSelectedPermissions()">
                        <label class="form-check-label" for="create_perm_${perm.id}">
                            <strong>${escapeHtml(perm.permissionName)}</strong>
                            ${perm.description ? `<br><small class="text-muted">${escapeHtml(perm.description)}</small>` : ''}
                        </label>
                    </div>
                </div>
            `;
        });
    });

    container.innerHTML = html;
}

// Update selected permissions for create modal
function updateCreateSelectedPermissions() {
    selectedPermissions = Array.from(document.querySelectorAll('.create-permission-checkbox:checked'))
        .map(cb => parseInt(cb.value));
}

// Save new role from create modal
async function saveNewRole() {
    try {
        const roleName = document.getElementById('createRoleName').value.trim();
        const displayName = document.getElementById('createDisplayName').value.trim();
        const description = document.getElementById('createDescription').value.trim();

        if (!roleName || !displayName) {
            showAlert('Role name and display name are required', 'warning');
            return;
        }

        const response = await fetch('/api/roles', {
            method: 'POST',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            },
            body: JSON.stringify({
                roleName,
                displayName,
                description: description || null
            })
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        const roleData = await response.json();

        // Save permissions if selected
        if (selectedPermissions.length > 0) {
            await updateRolePermissions(roleData.id, selectedPermissions);
        }

        createRoleModal.hide();
        showAlert('Role created successfully', 'success');
        loadRoles();
    } catch (error) {
        console.error('Error saving role:', error);
        showAlert('Error saving role: ' + error.message, 'danger');
    }
}

// Edit role - opens modal with edit tab active
async function editRole(roleId) {
    await loadRoleInModal(roleId, 'edit');
}

// View role details - opens modal with view tab active
async function viewRoleDetails(roleId) {
    await loadRoleInModal(roleId, 'view');
}

// Load role in the tabbed modal
async function loadRoleInModal(roleId, activeTab = 'view') {
    try {
        const response = await fetch(`/api/roles/${roleId}`);
        
        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }

        const role = await response.json();
        const canEdit = hasPermission('role:write');
        const canView = hasPermission('role:read');
        
        currentRoleId = roleId;
        document.getElementById('roleId').value = roleId;
        document.getElementById('canEditRole').value = canEdit.toString();
        document.getElementById('roleModalTitle').textContent = role.displayName || role.roleName;
        
        // Populate basic fields
        document.getElementById('roleName').value = role.roleName;
        document.getElementById('roleName').readOnly = true; // Can't change role name
        document.getElementById('displayName').value = role.displayName || '';
        document.getElementById('roleDescription').value = role.description || '';
        
        // Load role permissions
        const permResponse = await fetch(`/api/roles/${roleId}/permissions`);
        const rolePermissions = await permResponse.json();
        selectedPermissions = rolePermissions.map(rp => rp.permissionId);
        
        // Display permissions in details tab
        await displayPermissionsInDetailsTab(rolePermissions, canEdit);
        
        // Load members
        await loadRoleMembers(roleId, canEdit);
        
        // Update member count badge
        document.getElementById('memberCountBadge').textContent = role.memberCount || 0;
        
        // Configure edit mode
        if (canEdit) {
            document.getElementById('displayName').readOnly = false;
            document.getElementById('roleDescription').readOnly = false;
            document.getElementById('saveRoleBtn').style.display = 'inline-block';
            document.getElementById('addMemberSection').style.display = 'block';
        } else {
            document.getElementById('displayName').readOnly = true;
            document.getElementById('roleDescription').readOnly = true;
            document.getElementById('saveRoleBtn').style.display = 'none';
            document.getElementById('addMemberSection').style.display = 'none';
        }
        
        // Show/hide tabs based on permissions
        const detailsTab = document.getElementById('details-tab');
        const membersTab = document.getElementById('members-tab');
        
        if (!canView && !canEdit) {
            showAlert('You do not have permission to view this role', 'danger');
            return;
        }
        
        // Activate the requested tab
        if (activeTab === 'edit' && canEdit) {
            // Switch to permissions tab for editing
            const tab = new bootstrap.Tab(document.getElementById('permissions-tab'));
            tab.show();
        } else {
            // Default to permissions tab
            const tab = new bootstrap.Tab(document.getElementById('permissions-tab'));
            tab.show();
        }

        // Load role select for adding roles to roles
        await loadAllRoles();
        
        roleModal.show();
    } catch (error) {
        console.error('Error loading role:', error);
        showAlert('Error loading role: ' + error.message, 'danger');
    }
}

// Display permissions in the details tab
async function displayPermissionsInDetailsTab(rolePermissions, canEdit) {
    const container = document.getElementById('permissionsContainer');
    
    if (allPermissions.length === 0) {
        container.innerHTML = `
            <div class="alert alert-info m-3">
                <i class="bi bi-info-circle"></i> No permissions available
            </div>
        `;
        return;
    }

    const groupedByCategory = {};
    allPermissions.forEach(perm => {
        if (!groupedByCategory[perm.category]) {
            groupedByCategory[perm.category] = [];
        }
        groupedByCategory[perm.category].push(perm);
    });

    let html = '';
    Object.keys(groupedByCategory).forEach(category => {
        html += `
            <div class="card-header bg-light">
                <strong>${escapeHtml(category)}</strong>
            </div>
        `;
        
        groupedByCategory[category].forEach(perm => {
            const isSelected = rolePermissions.some(rp => rp.permissionId === perm.id);
            const disabled = !canEdit ? 'disabled' : '';
            html += `
                <div class="card-body border-bottom py-2">
                    <div class="form-check">
                        <input class="form-check-input permission-checkbox" type="checkbox" 
                               id="perm_${perm.id}" value="${perm.id}" ${isSelected ? 'checked' : ''} ${disabled}
                               onchange="updateSelectedPermissions()">
                        <label class="form-check-label" for="perm_${perm.id}">
                            <strong>${escapeHtml(perm.permissionName)}</strong>
                            ${perm.description ? `<br><small class="text-muted">${escapeHtml(perm.description)}</small>` : ''}
                        </label>
                    </div>
                </div>
            `;
        });
    });

    container.innerHTML = html;
}

// Update selected permissions
function updateSelectedPermissions() {
    selectedPermissions = Array.from(document.querySelectorAll('.permission-checkbox:checked'))
        .map(cb => parseInt(cb.value));
}

// Load role members (users and roles)
async function loadRoleMembers(roleId, canEdit) {
    try {
        const response = await fetch(`/api/roles/${roleId}`);
        const role = await response.json();
        
        const membersList = role.members || [];
        const container = document.getElementById('membersContainer');
        
        if (membersList.length === 0) {
            container.innerHTML = '<div class="card-body text-center text-muted py-4"><em>No members or linked roles</em></div>';
            return;
        }
        
        const membersHtml = membersList.map(member => {
            // Determine if this is a user or a role
            const isUser = member.memberType === 'User' || member.email;
            const isAllUsersRole = role.roleName === 'AllUsers' && isUser;
            const isAdminRole = role.roleName === 'Administrators';
            const isSystemAdmin = member.isSystemAdmin === true;
            
            // Determine if remove button should be disabled
            const cannotRemove = 
                (isAllUsersRole) || // Cannot remove from AllUsers role
                (isAdminRole && isSystemAdmin); // Cannot remove System Admin from Administrators
            
            if (isUser) {
                return `
                    <div class="d-flex justify-content-between align-items-center p-3 border-bottom">
                        <div>
                            <strong><i class="bi bi-person-circle"></i> ${escapeHtml(member.name || member.email)}</strong>
                            <br><small class="text-muted">${escapeHtml(member.email)}</small>
                            ${isSystemAdmin ? '<br><span class="badge bg-danger">System Administrator</span>' : ''}
                        </div>
                        ${canEdit && !cannotRemove ? `
                            <button type="button" class="btn btn-sm btn-outline-danger" 
                                    onclick="removeUserFromRole(${roleId}, ${member.id})">
                                <i class="bi bi-trash"></i> Remove
                            </button>
                        ` : canEdit ? `
                            <button type="button" class="btn btn-sm btn-outline-secondary" disabled title="Cannot remove this member">
                                <i class="bi bi-lock"></i> Protected
                            </button>
                        ` : ''}
                    </div>
                `;
            } else {
                return `
                    <div class="d-flex justify-content-between align-items-center p-3 border-bottom">
                        <div>
                            <strong><i class="bi bi-shield-check"></i> ${escapeHtml(member.name || member.roleName)}</strong>
                            <br><small class="text-muted">${escapeHtml(member.roleName)}</small>
                        </div>
                        ${canEdit ? `
                            <button type="button" class="btn btn-sm btn-outline-danger" 
                                    onclick="removeRoleFromRole(${roleId}, ${member.id})">
                                <i class="bi bi-trash"></i> Remove
                            </button>
                        ` : ''}
                    </div>
                `;
            }
        }).join('');
        
        container.innerHTML = membersHtml;
    } catch (error) {
        console.error('Error loading members:', error);
        document.getElementById('membersContainer').innerHTML = 
            '<div class="card-body text-center text-danger py-4">Error loading members</div>';
    }
}

// Save role (from modal)
async function saveRole() {
    try {
        const roleId = document.getElementById('roleId').value;
        const displayName = document.getElementById('displayName').value.trim();
        const description = document.getElementById('roleDescription').value.trim();

        if (!displayName) {
            showAlert('Display name is required', 'warning');
            return;
        }

        const response = await fetch(`/api/roles/${roleId}`, {
            method: 'PUT',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            },
            body: JSON.stringify({
                displayName,
                description: description || null
            })
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        // Update permissions
        await updateRolePermissions(roleId, selectedPermissions);

        showAlert('Role updated successfully', 'success');
        loadRoles();
        
        // Reload the modal to show updated data
        await loadRoleInModal(roleId, 'edit');
        
        // Trigger role recalculation
        await triggerRoleRecalculation(roleId);
    } catch (error) {
        console.error('Error saving role:', error);
        showAlert('Error saving role: ' + error.message, 'danger');
    }
}

// Update role permissions
async function updateRolePermissions(roleId, permissionIds) {
    try {
        const response = await fetch(`/api/roles/${roleId}/permissions`, {
            method: 'PUT',
            headers: {
                'Content-Type': 'application/json',
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            },
            body: JSON.stringify({ permissionIds })
        });

        if (!response.ok) {
            throw new Error(`HTTP ${response.status}`);
        }
    } catch (error) {
        console.error('Error updating permissions:', error);
        throw error;
    }
}

// Add user to role
async function addUserToRole() {
    const roleId = currentRoleId;
    const userSelect = document.getElementById('userSelect');
    const userId = userSelect.value;

    if (!userId) {
        showAlert('Please select a user', 'warning');
        return;
    }

    try {
        const response = await fetch(`/api/roles/${roleId}/users/${userId}`, {
            method: 'POST',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        userSelect.value = '';
        showAlert('User added successfully', 'success');
        
        // Reload members and update count
        await loadRoleMembers(roleId, true);
        const roleResponse = await fetch(`/api/roles/${roleId}`);
        const role = await roleResponse.json();
        document.getElementById('memberCountBadge').textContent = (role.memberCount || 0) + (role.linkedRoleCount || 0);
        loadRoles();
        
        // Trigger recalculation
        await triggerRoleRecalculation(roleId);
    } catch (error) {
        console.error('Error adding user:', error);
        showAlert('Error adding user: ' + error.message, 'danger');
    }
}

// Add role to role
async function addRoleToRole() {
    const roleId = currentRoleId;
    const roleSelect = document.getElementById('roleSelect');
    const linkedRoleId = roleSelect.value;

    if (!linkedRoleId) {
        showAlert('Please select a role', 'warning');
        return;
    }

    try {
        const response = await fetch(`/api/roles/${roleId}/roles/${linkedRoleId}`, {
            method: 'POST',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        roleSelect.value = '';
        showAlert('Role added successfully', 'success');
        
        // Reload members and update count
        await loadRoleMembers(roleId, true);
        const roleResponse = await fetch(`/api/roles/${roleId}`);
        const role = await roleResponse.json();
        document.getElementById('memberCountBadge').textContent = (role.memberCount || 0) + (role.linkedRoleCount || 0);
        loadRoles();
        
        // Trigger recalculation
        await triggerRoleRecalculation(roleId);
    } catch (error) {
        console.error('Error adding role:', error);
        showAlert('Error adding role: ' + error.message, 'danger');
    }
}

// Remove user from role
async function removeUserFromRole(roleId, userId) {
    if (!confirm('Are you sure you want to remove this user from the role?')) {
        return;
    }

    try {
        const response = await fetch(`/api/roles/${roleId}/users/${userId}`, {
            method: 'DELETE',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        showAlert('User removed successfully', 'success');
        
        // Reload members and update count
        await loadRoleMembers(roleId, true);
        const roleResponse = await fetch(`/api/roles/${roleId}`);
        const role = await roleResponse.json();
        document.getElementById('memberCountBadge').textContent = (role.memberCount || 0) + (role.linkedRoleCount || 0);
        loadRoles();
        
        // Trigger recalculation
        await triggerRoleRecalculation(roleId);
    } catch (error) {
        console.error('Error removing user:', error);
        showAlert('Error removing user: ' + error.message, 'danger');
    }
}

// Remove role from role
async function removeRoleFromRole(roleId, linkedRoleId) {
    if (!confirm('Are you sure you want to remove this role from the role?')) {
        return;
    }

    try {
        const response = await fetch(`/api/roles/${roleId}/roles/${linkedRoleId}`, {
            method: 'DELETE',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        showAlert('Role removed successfully', 'success');
        
        // Reload members and update count
        await loadRoleMembers(roleId, true);
        const roleResponse = await fetch(`/api/roles/${roleId}`);
        const role = await roleResponse.json();
        document.getElementById('memberCountBadge').textContent = (role.memberCount || 0) + (role.linkedRoleCount || 0);
        loadRoles();
        
        // Trigger recalculation
        await triggerRoleRecalculation(roleId);
    } catch (error) {
        console.error('Error removing role:', error);
        showAlert('Error removing role: ' + error.message, 'danger');
    }
}

// Delete role
function deleteRole(roleId, roleName) {
    currentRoleId = roleId;
    document.getElementById('deleteRoleName').textContent = roleName;
    deleteModal.show();
}

// Confirm delete
async function confirmDelete() {
    if (!currentRoleId) return;

    try {
        const response = await fetch(`/api/roles/${currentRoleId}`, {
            method: 'DELETE',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (!response.ok) {
            const error = await response.json();
            throw new Error(error.error || `HTTP ${response.status}`);
        }

        deleteModal.hide();
        showAlert('Role deleted successfully', 'success');
        loadRoles();
    } catch (error) {
        console.error('Error deleting role:', error);
        showAlert('Error deleting role: ' + error.message, 'danger');
    }
}

// Trigger role recalculation in effective permissions service
async function triggerRoleRecalculation(roleId) {
    try {
        const response = await fetch(`/api/effective-permissions/roles/${roleId}/recalculate`, {
            method: 'POST',
            headers: {
                'RequestVerificationToken': document.querySelector('[name="__RequestVerificationToken"]')?.value || ''
            }
        });

        if (response.ok) {
            console.log('Role recalculation triggered successfully');
        }
    } catch (error) {
        console.error('Error triggering role recalculation:', error);
    }
}

// Utility function to escape HTML
function escapeHtml(text) {
    if (!text) return '';
    const div = document.createElement('div');
    div.textContent = text;
    return div.innerHTML;
}

// Show alert message
function showAlert(message, type = 'info') {
    const alertId = 'alert_' + Date.now();
    const alertHtml = `
        <div id="${alertId}" class="alert alert-${type} alert-dismissible fade show" role="alert" style="margin-top: 10px;">
            ${message}
            <button type="button" class="btn-close" data-bs-dismiss="alert"></button>
        </div>
    `;
    
    const container = document.querySelector('.container-fluid');
    if (container) {
        container.insertAdjacentHTML('afterbegin', alertHtml);
        
        setTimeout(() => {
            const alert = document.getElementById(alertId);
            if (alert) {
                alert.remove();
            }
        }, 5000);
    }
}
