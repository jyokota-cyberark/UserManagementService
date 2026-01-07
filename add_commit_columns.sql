-- Add IsCommitted tracking columns to FieldMappings table

-- Add IsCommitted column
ALTER TABLE "FieldMappings" 
ADD COLUMN IF NOT EXISTS "IsCommitted" boolean DEFAULT false NOT NULL;

-- Add CommittedAt timestamp
ALTER TABLE "FieldMappings" 
ADD COLUMN IF NOT EXISTS "CommittedAt" timestamp with time zone;

-- Add CommittedBy user tracking
ALTER TABLE "FieldMappings" 
ADD COLUMN IF NOT EXISTS "CommittedBy" text;

-- Backfill existing mappings as committed
UPDATE "FieldMappings" 
SET "IsCommitted" = true, 
    "CommittedAt" = "CreatedAt",
    "CommittedBy" = 'migration-backfill'
WHERE "IsCommitted" = false;

-- Verify the columns were added
SELECT column_name, data_type, is_nullable 
FROM information_schema.columns 
WHERE table_name = 'FieldMappings' 
  AND column_name IN ('IsCommitted', 'CommittedAt', 'CommittedBy')
ORDER BY column_name;
