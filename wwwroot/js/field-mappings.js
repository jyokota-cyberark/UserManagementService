// Field Mappings Module - Redesigned for Schema Pairs with Visual Connections
const FieldMappings = (() => {
    const API_BASE = '/api/fieldmapping';

    let schemaPairs = [];
    let currentPair = null;
    let sourceSchema = [];
    let targetSchema = [];
    let targetSchemaSource = null; // 'schema-registry' or 'local-schema'
    let currentMappings = [];
    let localEntityTypes = [];
    let kafkaSchemaSubjects = [];

    // Modals
    let schemaPairModal = null;
    let mappingModal = null;

    /**
     * Initialize
     */
    async function initialize() {
        initializeModals();
        attachEventListeners();
        await loadAvailableSchemas();
        await loadSchemaPairs();
    }

    /**
     * Initialize Bootstrap modals
     */
    function initializeModals() {
        schemaPairModal = new bootstrap.Modal(document.getElementById('schemaPairModal'));
        mappingModal = new bootstrap.Modal(document.getElementById('mappingModal'));
    }

    /**
     * Attach event listeners
     */
    function attachEventListeners() {
        document.getElementById('addPairBtn')?.addEventListener('click', showAddPairModal);
        document.getElementById('createPairBtn')?.addEventListener('click', createSchemaPair);
        document.getElementById('closeMappingViewerBtn')?.addEventListener('click', () => {
            document.getElementById('mappingVisualizer').style.display = 'none';
            currentPair = null;
        });
        document.getElementById('addMappingBtn')?.addEventListener('click', showAddMappingModal);
        document.getElementById('autoMapBtn')?.addEventListener('click', autoMapCurrentPair);
        document.getElementById('saveMappingBtn')?.addEventListener('click', saveMapping);
        document.getElementById('saveAllMappingsBtn')?.addEventListener('click', saveAllMappings);
        document.getElementById('generateAndMapBtn')?.addEventListener('click', generateAndMapSchema);

        // Mapping type radio change handler
        document.querySelectorAll('input[name="mappingType"]').forEach(radio => {
            radio.addEventListener('change', onMappingTypeChange);
        });
    }

    /**
     * Load available schemas (local entities and Kafka subjects)
     */
    async function loadAvailableSchemas() {
        try {
            // Load local entity types
            const localResponse = await fetch(`${API_BASE}/available-entity-types`);
            if (localResponse.ok) {
                localEntityTypes = await localResponse.json();
            }

            // Load Kafka Schema Registry subjects
            const kafkaResponse = await fetch('/api/schemaregistry/subjects');
            if (kafkaResponse.ok) {
                const kafkaData = await kafkaResponse.json();
                kafkaSchemaSubjects = kafkaData.subjects || [];
            }
        } catch (error) {
            console.error('Error loading schemas:', error);
            showAlert('Failed to load available schemas', 'danger');
        }
    }

    /**
     * Load schema pairs
     */
    async function loadSchemaPairs() {
        try {
            const response = await fetch(`${API_BASE}/schema-pairs`);
            if (!response.ok) {
                schemaPairs = [];
                renderSchemaPairsList();
                return;
            }

            schemaPairs = await response.json();
            renderSchemaPairsList();
        } catch (error) {
            console.error('Error loading schema pairs:', error);
            showAlert('Failed to load schema pairs', 'danger');
        }
    }

    /**
     * Render schema pairs list
     */
    function renderSchemaPairsList() {
        const container = document.getElementById('schemaPairsList');

        if (schemaPairs.length === 0) {
            container.innerHTML = `
                <div class="list-group-item text-center text-muted py-4">
                    <i class="bi bi-inbox display-4"></i>
                    <p class="mt-2">No schema pairs configured yet. Click "New Schema Pair" to get started.</p>
                </div>
            `;
            return;
        }

        container.innerHTML = schemaPairs.map(pair => `
            <div class="list-group-item list-group-item-action schema-pair-item"
                 data-entity="${pair.entityType}"
                 data-subject="${pair.targetSchemaSubject}"
                 onclick="FieldMappings.selectSchemaPair('${pair.entityType}', '${pair.targetSchemaSubject}')">
                <div class="d-flex w-100 justify-content-between align-items-center">
                    <div>
                        <h6 class="mb-1">
                            <span class="badge bg-info me-2">${pair.entityType}</span>
                            <i class="bi bi-arrow-right"></i>
                            <span class="badge bg-warning text-dark ms-2">${pair.targetSchemaSubject}</span>
                        </h6>
                        <p class="mb-1 small text-muted">
                            ${pair.mappingCount} total mappings
                            <span class="text-success">(${pair.activeMappingCount} active)</span>
                        </p>
                    </div>
                    <div>
                        <i class="bi bi-chevron-right"></i>
                    </div>
                </div>
            </div>
        `).join('');
    }

    /**
     * Select a schema pair to view/edit mappings
     */
    async function selectSchemaPair(entityType, targetSchemaSubject) {
        try {
            currentPair = { entityType, targetSchemaSubject };

            // Highlight selected pair
            document.querySelectorAll('.schema-pair-item').forEach(item => item.classList.remove('active'));
            document.querySelector(`[data-entity="${entityType}"][data-subject="${targetSchemaSubject}"]`)?.classList.add('active');

            // Load schemas
            const [sourceResp, targetResp] = await Promise.all([
                fetch(`${API_BASE}/schema/${entityType}`),
                fetch(`/api/schemaregistry/fields/${targetSchemaSubject}`)
            ]);

            if (!sourceResp.ok || !targetResp.ok) {
                throw new Error('Failed to load schemas');
            }

            sourceSchema = await sourceResp.json();
            const targetData = await targetResp.json();

            // Handle response format (either array of fields or object with fields + metadata)
            if (Array.isArray(targetData)) {
                targetSchema = targetData;
                targetSchemaSource = 'schema-registry';
            } else if (targetData.fields) {
                targetSchema = targetData.fields;
                targetSchemaSource = targetData.source || 'unknown';
                
                // Show warning if Schema Registry is unreachable
                if (targetData.warning) {
                    showAlert(targetData.warning, 'warning');
                }
            } else {
                throw new Error('Unexpected response format from schema endpoint');
            }

            // Load mappings for this pair
            const mappingsResp = await fetch(`${API_BASE}/${entityType}/mappings/${encodeURIComponent(targetSchemaSubject)}`);
            currentMappings = mappingsResp.ok ? await mappingsResp.json() : [];

            // Render visualizer
            renderMappingVisualizer();

            // Show visualizer
            document.getElementById('mappingVisualizer').style.display = '';
            document.getElementById('mappingVisualizer').scrollIntoView({ behavior: 'smooth' });
        } catch (error) {
            console.error('Error selecting schema pair:', error);
            showAlert('Failed to load schema pair details', 'danger');
        }
    }

    /**
     * Load target schema fields (helper for generated schemas)
     */
    async function loadTargetSchemaFields(schemaSubject) {
        try {
            const response = await fetch(`/api/schemaregistry/fields/${schemaSubject}`);
            if (!response.ok) throw new Error('Failed to load target schema');
            targetSchema = await response.json();
            currentMappings = []; // No mappings yet for newly generated schema
        } catch (error) {
            console.error('Error loading target schema fields:', error);
            throw error;
        }
    }

    /**
     * Render mapping visualizer with field connections
     */
    function renderMappingVisualizer() {
        // Update header
        document.getElementById('currentPairTitle').textContent = currentPair.entityType + ' → ' + currentPair.targetSchemaSubject;
        document.getElementById('currentPairSubtitle').textContent = `${currentMappings.length} field mappings`;
        document.getElementById('sourceEntityName').textContent = currentPair.entityType;
        
        // Update target schema name with warning indicator if using local schema
        const targetNameElement = document.getElementById('targetSchemaName');
        if (targetSchemaSource === 'local-schema') {
            targetNameElement.innerHTML = `
                <i class="bi bi-exclamation-triangle-fill text-warning me-2" 
                   title="Using local schema - Kafka Schema Registry unreachable"></i>
                ${currentPair.targetSchemaSubject}
                <small class="text-muted ms-2">(local schema)</small>
            `;
        } else {
            targetNameElement.innerHTML = `
                <i class="bi bi-database-check text-success me-2" 
                   title="Using Kafka Schema Registry"></i>
                ${currentPair.targetSchemaSubject}
            `;
        }

        // Render source fields
        const sourceList = document.getElementById('sourceFieldsList');
        sourceList.innerHTML = sourceSchema.map(field => {
            const mapping = currentMappings.find(m => m.sourceFieldName === field.fieldName);
            const isMapped = !!mapping;
            return `
                <div class="field-item ${isMapped ? 'mapped' : ''}"
                     id="source-${field.fieldName}"
                     data-field="${field.fieldName}"
                     data-mapping-id="${mapping ? mapping.id : ''}"
                     onclick="FieldMappings.onFieldClick('source', '${field.fieldName}')">
                    <div class="d-flex align-items-center">
                        <span class="badge bg-secondary me-2">${field.fieldType.substring(0, 3).toUpperCase()}</span>
                        <div class="flex-grow-1">
                            <strong>${field.displayName}</strong>
                            ${field.isRequired ? '<span class="badge bg-danger ms-1" style="font-size: 0.7rem;">Required</span>' : ''}
                            ${field.description ? `<br><small class="text-muted">${field.description}</small>` : ''}
                        </div>
                    </div>
                </div>
            `;
        }).join('');

        // Render target fields
        const targetList = document.getElementById('targetFieldsList');
        targetList.innerHTML = targetSchema.map(field => {
            const mapping = currentMappings.find(m => m.targetFieldName === field.fieldName);
            const isMapped = !!mapping;
            return `
                <div class="field-item ${isMapped ? 'mapped' : ''}"
                     id="target-${field.fieldName}"
                     data-field="${field.fieldName}"
                     data-mapping-id="${mapping ? mapping.id : ''}"
                     onclick="FieldMappings.onFieldClick('target', '${field.fieldName}')">
                    <div class="d-flex align-items-center">
                        <div class="flex-grow-1">
                            <strong>${field.displayName}</strong>
                            ${field.isRequired ? '<span class="badge bg-danger ms-1" style="font-size: 0.7rem;">Required</span>' : ''}
                            ${field.description ? `<br><small class="text-muted">${field.description}</small>` : ''}
                        </div>
                        <span class="badge bg-secondary ms-2">${field.fieldType.substring(0, 3).toUpperCase()}</span>
                    </div>
                </div>
            `;
        }).join('');

        // Draw connection lines
        setTimeout(() => {
            drawConnectionLines();
            setupScrollHandlers();
        }, 100);
    }

    /**
     * Setup scroll handlers to redraw lines on scroll
     */
    function setupScrollHandlers() {
        const sourceList = document.getElementById('sourceFieldsList');
        const targetList = document.getElementById('targetFieldsList');

        // Remove existing listeners if any
        sourceList.removeEventListener('scroll', drawConnectionLines);
        targetList.removeEventListener('scroll', drawConnectionLines);

        // Add scroll listeners
        sourceList.addEventListener('scroll', drawConnectionLines);
        targetList.addEventListener('scroll', drawConnectionLines);
    }

    /**
     * Draw SVG connection lines between mapped fields
     */
    function drawConnectionLines() {
        const canvas = document.getElementById('connectionCanvas');
        if (!canvas) return;

        const canvasRect = canvas.getBoundingClientRect();

        // Clear existing lines
        canvas.innerHTML = '';

        currentMappings.forEach(mapping => {
            if (!mapping.sourceFieldName) return; // Skip calculated fields

            const sourceEl = document.getElementById(`source-${mapping.sourceFieldName}`);
            const targetEl = document.getElementById(`target-${mapping.targetFieldName}`);

            if (!sourceEl || !targetEl) return;

            const sourceRect = sourceEl.getBoundingClientRect();
            const targetRect = targetEl.getBoundingClientRect();

            // Calculate positions relative to canvas
            const x1 = sourceRect.right - canvasRect.left;
            const y1 = sourceRect.top + sourceRect.height / 2 - canvasRect.top;
            const x2 = targetRect.left - canvasRect.left;
            const y2 = targetRect.top + targetRect.height / 2 - canvasRect.top;

            // Create Bezier curve path
            const midX = (x1 + x2) / 2;
            const path = `M ${x1} ${y1} C ${midX} ${y1}, ${midX} ${y2}, ${x2} ${y2}`;

            // Create path element
            const pathEl = document.createElementNS('http://www.w3.org/2000/svg', 'path');
            pathEl.setAttribute('d', path);
            pathEl.setAttribute('class', `connection-line ${mapping.mappingType}`);
            pathEl.setAttribute('data-mapping-id', mapping.id);

            // Add tooltip on hover
            pathEl.innerHTML = `<title>${mapping.sourceFieldName} → ${mapping.targetFieldName} (${mapping.mappingType})</title>`;

            // Add click handler to edit mapping
            pathEl.style.pointerEvents = 'all';
            pathEl.style.cursor = 'pointer';
            pathEl.addEventListener('click', (e) => {
                e.stopPropagation();
                showEditMappingModal(mapping.id);
            });

            canvas.appendChild(pathEl);
        });
    }

    /**
     * Show add schema pair modal
     */
    function showAddPairModal() {
        // Populate existing schema dropdowns
        const pairSourceEntity = document.getElementById('pairSourceEntity');
        if (pairSourceEntity) {
            pairSourceEntity.innerHTML =
                '<option value="">-- Select Local Entity --</option>' +
                localEntityTypes.map(et => `<option value="${et.value}">${et.label}</option>`).join('');
        }

        const pairTargetSchema = document.getElementById('pairTargetSchema');
        if (pairTargetSchema) {
            pairTargetSchema.innerHTML =
                '<option value="">-- Select Existing Kafka Schema --</option>' +
                kafkaSchemaSubjects.map(s => `<option value="${s}">${s}</option>`).join('');
        }

        // Populate generate schema dropdown
        const generateSourceEntity = document.getElementById('generateSourceEntity');
        if (generateSourceEntity) {
            generateSourceEntity.innerHTML =
                '<option value="">-- Select Local Entity to Generate From --</option>' +
                localEntityTypes.map(et => `<option value="${et.value}">${et.label}</option>`).join('');
            
            // Remove existing listener and add new one
            generateSourceEntity.removeEventListener('change', onGenerateSourceEntityChange);
            generateSourceEntity.addEventListener('change', onGenerateSourceEntityChange);
        }

        // Tab change listeners - use Bootstrap's tab events
        const existingTab = document.getElementById('existingTab');
        const generateTab = document.getElementById('generateTab');
        
        if (existingTab && generateTab) {
            existingTab.addEventListener('shown.bs.tab', updateSchemaPairModalButtons);
            generateTab.addEventListener('shown.bs.tab', updateSchemaPairModalButtons);
        }

        // Show/hide buttons based on initial active tab
        updateSchemaPairModalButtons();

        schemaPairModal.show();
    }

    /**
     * Update which buttons are visible based on active tab
     */
    function updateSchemaPairModalButtons() {
        const generateTab = document.getElementById('generateTab');
        const createPairBtn = document.getElementById('createPairBtn');
        const generateAndMapBtn = document.getElementById('generateAndMapBtn');
        
        if (!generateTab || !createPairBtn || !generateAndMapBtn) return;
        
        const isGenerateTab = generateTab.classList.contains('active');
        createPairBtn.style.display = isGenerateTab ? 'none' : 'block';
        generateAndMapBtn.style.display = isGenerateTab ? 'block' : 'none';
    }

    /**
     * Handle generate source entity selection
     */
    async function onGenerateSourceEntityChange() {
        const generateSourceEntity = document.getElementById('generateSourceEntity');
        const preview = document.getElementById('generatedSchemaPreview');
        const helpText = document.getElementById('generateHelpText');
        
        if (!generateSourceEntity || !preview || !helpText) return;
        
        const entityType = generateSourceEntity.value;
        
        if (!entityType) {
            preview.style.display = 'none';
            helpText.style.display = 'none';
            return;
        }

        helpText.style.display = 'block';
        
        try {
            // Fetch the entity schema to preview what will be generated
            const response = await fetch(`${API_BASE}/schema/${entityType}`);
            if (!response.ok) throw new Error('Failed to load entity schema');
            
            const fields = await response.json();
            
            // Construct schema name from entity type
            const schemaName = `${entityType.toLowerCase()}-value`;
            
            document.getElementById('generatedSchemaName').textContent = schemaName;
            document.getElementById('generatedFieldCount').textContent = fields.length;
            document.getElementById('generatedFieldsList').textContent = 
                fields.slice(0, 5).map(f => f.fieldName).join(', ') + 
                (fields.length > 5 ? ` +${fields.length - 5} more` : '');
            
            preview.style.display = 'block';
        } catch (error) {
            console.error('Error loading entity schema:', error);
            preview.style.display = 'none';
        }
    }

    /**
     * Map C# type names to InventoryService FieldType enum values
     */
    function mapCSharpTypeToFieldType(csharpType) {
        const typeMap = {
            'string': 'String',
            'int': 'Integer',
            'int32': 'Integer',
            'long': 'Integer',
            'int64': 'Integer',
            'decimal': 'Decimal',
            'double': 'Decimal',
            'float': 'Decimal',
            'bool': 'Boolean',
            'boolean': 'Boolean',
            'datetime': 'DateTime',
            'datetimeoffset': 'DateTime',
            'date': 'Date',
            'timespan': 'Time',
            'guid': 'Guid',
            'byte[]': 'Binary',
            'text': 'Text'
        };
        
        const normalized = (csharpType || 'string').toLowerCase().replace(/\?$/, '').trim();
        return typeMap[normalized] || 'String';
    }

    /**
     * Generate schema from local entity and create mapping pair
     */
    async function generateAndMapSchema() {
        const entityType = document.getElementById('generateSourceEntity').value;
        
        if (!entityType) {
            showAlert('Please select a source entity', 'warning');
            return;
        }

        try {
            showAlert('Generating external schema from local entity...', 'info');
            
            // Step 1: Get local entity schema
            const entityResponse = await fetch(`${API_BASE}/schema/${entityType}`);
            if (!entityResponse.ok) throw new Error('Failed to load entity schema');
            const fields = await entityResponse.json();

            // Step 2: Generate Avro schema using our new schema builder (InventoryService endpoint)
            const requestBody = {
                TypeName: entityType,
                Fields: fields.map((f, index) => ({
                    FieldName: f.fieldName || f.FieldName,
                    DisplayName: f.displayName || f.DisplayName || f.fieldName || f.FieldName,
                    FieldType: mapCSharpTypeToFieldType(f.fieldType || f.FieldType),
                    IsRequired: f.isRequired !== undefined ? f.isRequired : (f.IsRequired || false),
                    DisplayOrder: index,
                    HelpText: f.helpText || f.HelpText || f.description || f.Description || '',
                    IsSearchable: f.isSearchable !== undefined ? f.isSearchable : (f.IsSearchable || false)
                }))
            };

            console.log('Sending schema generation request:', requestBody);

            const generateResponse = await fetch('http://localhost:5002/api/schema-builder/schema-from-fields', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify(requestBody)
            });
            
            if (!generateResponse.ok) {
                const errorData = await generateResponse.json();
                console.error('Schema generation failed:', errorData);
                throw new Error(`Failed to generate schema: ${errorData.error || generateResponse.statusText}`);
            }
            const generatedSchemaData = await generateResponse.json();

            // Step 3: Create pending external schema in Registry
            const schemaSubject = `${entityType.toLowerCase()}-value`;
            const schemaResponse = await fetch('/api/schemaregistry/register', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    Subject: schemaSubject,
                    SchemaJson: generatedSchemaData.avroSchema
                })
            });

            if (!schemaResponse.ok) {
                const errorData = await schemaResponse.json();
                console.error('Schema registration failed:', errorData);
                throw new Error(`Failed to register external schema: ${errorData.message || schemaResponse.statusText}`);
            }

            schemaPairModal.hide();
            await loadAvailableSchemas(); // Refresh available schemas list
            
            // Step 4: Auto-open field mapping view with newly created pair
            currentPair = {
                entityType: entityType,
                targetSchemaSubject: schemaSubject,
                isNewlyGenerated: true
            };
            
            sourceSchema = fields;
            await loadTargetSchemaFields(schemaSubject);
            
            renderMappingVisualizer();
            showAlert(`✓ External schema generated! Now refine your field mappings.`, 'success');
            
        } catch (error) {
            console.error('Error generating schema:', error);
            showAlert(`Failed to generate schema: ${error.message}`, 'danger');
        }
    }

    /**
     * Create new schema pair (by navigating to it)
     */
    async function createSchemaPair() {
        const entityType = document.getElementById('pairSourceEntity').value;
        const targetSubject = document.getElementById('pairTargetSchema').value;

        if (!entityType || !targetSubject) {
            showAlert('Please select both source and target schemas', 'warning');
            return;
        }

        schemaPairModal.hide();
        await selectSchemaPair(entityType, targetSubject);

        // Auto-map by default on creation
        await autoMapCurrentPair();

        await loadSchemaPairs(); // Refresh pairs list
    }

    /**
     * Auto-map current pair
     */
    async function autoMapCurrentPair() {
        if (!currentPair) return;

        try {
            showAlert('Auto-mapping fields with matching names...', 'info');

            const response = await fetch(
                `${API_BASE}/${currentPair.entityType}/auto-map/${encodeURIComponent(currentPair.targetSchemaSubject)}`,
                {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify({
                        SourceSchema: sourceSchema.map(f => ({ Name: f.fieldName, Type: f.fieldType })),
                        TargetSchema: targetSchema.map(f => ({ Name: f.fieldName, Type: f.fieldType }))
                    })
                }
            );

            if (!response.ok) throw new Error('Auto-map failed');

            currentMappings = await response.json();
            const newMappings = currentMappings.filter(m => m.isDefault);
            showAlert(`Auto-mapped ${newMappings.length} fields`, 'success');

            renderMappingVisualizer();
            await loadSchemaPairs(); // Refresh counts
        } catch (error) {
            console.error('Error auto-mapping:', error);
            showAlert('Failed to auto-map fields', 'danger');
        }
    }

    /**
     * Show add mapping modal
     */
    function showAddMappingModal() {
        if (!currentPair) return;

        // Populate field selects
        document.getElementById('sourceFieldSelect').innerHTML =
            '<option value="">-- None (for calculated) --</option>' +
            sourceSchema.map(f => `<option value="${f.fieldName}">${f.displayName}</option>`).join('');

        document.getElementById('targetFieldSelect').innerHTML =
            '<option value="">-- Select Target Field --</option>' +
            targetSchema.map(f => `<option value="${f.fieldName}">${f.displayName}</option>`).join('');

        // Reset form
        document.getElementById('mappingTypeDirect').checked = true;
        document.getElementById('mappingRuleInput').value = '';
        document.getElementById('saveMappingBtn').removeAttribute('data-mapping-id');
        document.getElementById('mappingModalLabel').textContent = 'Add Field Mapping';

        // Show save button and hide delete button
        const saveBtn = document.getElementById('saveMappingBtn');
        if (saveBtn) saveBtn.style.display = '';
        
        const deleteBtn = document.getElementById('deleteMappingBtn');
        if (deleteBtn) deleteBtn.style.display = 'none';

        onMappingTypeChange();

        mappingModal.show();
    }

    /**
     * Handle mapping type change
     */
    function onMappingTypeChange() {
        const mappingType = document.querySelector('input[name="mappingType"]:checked')?.value || 'direct';
        const ruleContainer = document.getElementById('ruleSelectContainer');
        const expressionContainer = document.getElementById('expressionContainer');

        ruleContainer.style.display = 'none';
        expressionContainer.style.display = 'none';

        if (mappingType === 'rule') {
            ruleContainer.style.display = '';
        } else if (mappingType === 'calculated') {
            expressionContainer.style.display = '';
        }
    }

    /**
     * Save mapping (create or update)
     */
    async function saveMapping() {
        if (!currentPair) return;

        const sourceField = document.getElementById('sourceFieldSelect').value || null;
        const targetField = document.getElementById('targetFieldSelect').value;
        const mappingType = document.querySelector('input[name="mappingType"]:checked')?.value || 'direct';
        const mappingId = document.getElementById('saveMappingBtn').getAttribute('data-mapping-id');

        if (!targetField) {
            showAlert('Please select a target field', 'warning');
            return;
        }

        try {
            if (mappingId) {
                // Update existing mapping
                const request = {
                    sourceFieldName: sourceField,
                    targetFieldName: targetField,
                    mappingType: mappingType,
                    transformationRuleId: null,
                    customExpression: mappingType === 'calculated' ? document.getElementById('mappingRuleInput').value : null,
                    isActive: true
                };

                const response = await fetch(`${API_BASE}/mappings/${mappingId}`, {
                    method: 'PUT',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(request)
                });

                if (!response.ok) {
                    const error = await response.json();
                    throw new Error(error.error || 'Failed to update mapping');
                }

                const updatedMapping = await response.json();
                const index = currentMappings.findIndex(m => m.id === parseInt(mappingId));
                if (index !== -1) {
                    currentMappings[index] = updatedMapping;
                }

                showAlert('Mapping updated successfully', 'success');
            } else {
                // Create new mapping
                const request = {
                    entityType: currentPair.entityType,
                    targetSchemaSubject: currentPair.targetSchemaSubject,
                    sourceFieldName: sourceField,
                    targetFieldName: targetField,
                    mappingType: mappingType,
                    transformationRuleId: null,
                    customExpression: mappingType === 'calculated' ? document.getElementById('mappingRuleInput').value : null,
                    priority: currentMappings.length,
                    isActive: true
                };

                const response = await fetch(`${API_BASE}/${currentPair.entityType}/mappings`, {
                    method: 'POST',
                    headers: { 'Content-Type': 'application/json' },
                    body: JSON.stringify(request)
                });

                if (!response.ok) {
                    const error = await response.json();
                    throw new Error(error.error || 'Failed to save mapping');
                }

                const savedMapping = await response.json();
                currentMappings.push(savedMapping);

                showAlert('Mapping saved successfully', 'success');
            }

            mappingModal.hide();
            renderMappingVisualizer();
            await loadSchemaPairs(); // Refresh counts
        } catch (error) {
            console.error('Error saving mapping:', error);
            showAlert('Failed to save mapping: ' + error.message, 'danger');
        }
    }

    /**
     * Save all mappings for the current schema pair
     */
    async function saveAllMappings() {
        if (!currentPair) return;

        try {
            const saveBtn = document.getElementById('saveAllMappingsBtn');
            const originalText = saveBtn.innerHTML;
            saveBtn.disabled = true;
            saveBtn.innerHTML = '<i class="bi bi-hourglass-split"></i> Saving...';

            // The mappings are already saved individually when created/edited
            // This function serves as a visual confirmation and triggers a refresh
            await loadSchemaPairs();
            renderMappingVisualizer();

            // Show success feedback
            saveBtn.innerHTML = '<i class="bi bi-check-circle-fill"></i> Saved!';
            saveBtn.classList.remove('btn-success');
            saveBtn.classList.add('btn-outline-success');
            
            setTimeout(() => {
                saveBtn.innerHTML = originalText;
                saveBtn.classList.remove('btn-outline-success');
                saveBtn.classList.add('btn-success');
                saveBtn.disabled = false;
            }, 2000);

            showAlert('All mappings saved successfully', 'success');
        } catch (error) {
            console.error('Error saving mappings:', error);
            showAlert('Failed to save mappings: ' + error.message, 'danger');
            
            const saveBtn = document.getElementById('saveAllMappingsBtn');
            saveBtn.disabled = false;
            saveBtn.innerHTML = '<i class="bi bi-check-circle"></i> Save All Mappings';
        }
    }

    /**
     * Show add mapping modal with target field pre-selected
     */
    function showAddMappingModalWithTargetField(targetFieldName) {
        if (!currentPair) return;

        // Populate field selects
        document.getElementById('sourceFieldSelect').innerHTML =
            '<option value="">-- None (for calculated) --</option>' +
            sourceSchema.map(f => `<option value="${f.fieldName}">${f.displayName}</option>`).join('');

        document.getElementById('targetFieldSelect').innerHTML =
            '<option value="">-- Select Target Field --</option>' +
            targetSchema.map(f => `<option value="${f.fieldName}" ${f.fieldName === targetFieldName ? 'selected' : ''}>${f.displayName}</option>`).join('');

        // Reset form
        document.getElementById('mappingTypeDirect').checked = true;
        document.getElementById('mappingRuleInput').value = '';
        document.getElementById('saveMappingBtn').removeAttribute('data-mapping-id');
        document.getElementById('mappingModalLabel').textContent = 'Add Field Mapping';

        // Show save button and hide delete button
        const saveBtn = document.getElementById('saveMappingBtn');
        if (saveBtn) saveBtn.style.display = '';
        
        const deleteBtn = document.getElementById('deleteMappingBtn');
        if (deleteBtn) deleteBtn.style.display = 'none';

        onMappingTypeChange();

        mappingModal.show();
    }

    /**
     * Handle field click - show edit modal for existing mapping or add modal for new mapping
     */
    function onFieldClick(side, fieldName) {
        let mapping;

        if (side === 'source') {
            mapping = currentMappings.find(m => m.sourceFieldName === fieldName);
            if (mapping) {
                showEditMappingModal(mapping.id);
            }
        } else {
            // Target field click
            mapping = currentMappings.find(m => m.targetFieldName === fieldName);
            if (mapping) {
                showEditMappingModal(mapping.id);
            } else {
                // Unmapped target field - open add mapping modal with target field pre-selected
                showAddMappingModalWithTargetField(fieldName);
            }
        }
    }

    /**
     * Show edit mapping modal
     */
    function showEditMappingModal(id) {
        const mapping = currentMappings.find(m => m.id === id);
        if (!mapping) return;

        // Populate field selects
        document.getElementById('sourceFieldSelect').innerHTML =
            '<option value="">-- None (for calculated) --</option>' +
            sourceSchema.map(f => `<option value="${f.fieldName}" ${f.fieldName === mapping.sourceFieldName ? 'selected' : ''}>${f.displayName}</option>`).join('');

        document.getElementById('targetFieldSelect').innerHTML =
            '<option value="">-- Select Target Field --</option>' +
            targetSchema.map(f => `<option value="${f.fieldName}" ${f.fieldName === mapping.targetFieldName ? 'selected' : ''}>${f.displayName}</option>`).join('');

        // Set mapping type
        if (mapping.mappingType === 'direct') {
            document.getElementById('mappingTypeDirect').checked = true;
        } else if (mapping.mappingType === 'rule') {
            document.getElementById('mappingTypeRule').checked = true;
        } else if (mapping.mappingType === 'calculated') {
            document.getElementById('mappingTypeCalculated').checked = true;
        }

        // Set expression if calculated
        if (mapping.customExpression) {
            document.getElementById('mappingRuleInput').value = mapping.customExpression;
        }

        onMappingTypeChange();

        // Store the mapping ID for update
        document.getElementById('saveMappingBtn').setAttribute('data-mapping-id', id);
        document.getElementById('mappingModalLabel').textContent = 'Edit Field Mapping';

        // Show save button (in case it was hidden)
        const saveBtn = document.getElementById('saveMappingBtn');
        if (saveBtn) saveBtn.style.display = '';

        // Show and setup delete button
        const deleteBtn = document.getElementById('deleteMappingBtn');
        if (deleteBtn) {
            deleteBtn.style.display = '';
            deleteBtn.onclick = () => deleteMapping(id);
        }

        mappingModal.show();
    }

    /**
     * Delete mapping
     */
    async function deleteMapping(id) {
        if (!confirm('Are you sure you want to delete this mapping?')) {
            return;
        }

        try {
            const response = await fetch(`${API_BASE}/mappings/${id}`, {
                method: 'DELETE'
            });

            if (!response.ok) throw new Error('Failed to delete mapping');

            currentMappings = currentMappings.filter(m => m.id !== id);
            mappingModal.hide();
            showAlert('Mapping deleted successfully', 'success');

            renderMappingVisualizer();
            await loadSchemaPairs();
        } catch (error) {
            console.error('Error deleting mapping:', error);
            showAlert('Failed to delete mapping: ' + error.message, 'danger');
        }
    }

    /**
     * Show alert message
     */
    function showAlert(message, type) {
        const alertDiv = document.createElement('div');
        alertDiv.className = `alert alert-${type} alert-dismissible fade show position-fixed`;
        alertDiv.style.cssText = 'top: 20px; right: 20px; z-index: 9999; min-width: 300px;';
        alertDiv.innerHTML = `
            ${message}
            <button type="button" class="btn-close" data-bs-dismiss="alert"></button>
        `;
        document.body.appendChild(alertDiv);
        setTimeout(() => alertDiv.remove(), 5000);
    }

    // Public API
    return {
        initialize,
        selectSchemaPair,
        onFieldClick
    };
})();
