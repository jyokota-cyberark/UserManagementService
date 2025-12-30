using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace UserManagementService.Migrations.Transformation
{
    /// <inheritdoc />
    public partial class AddJobIdToTransformationJobQueue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Add JobId column if it doesn't exist (nullable first)
            migrationBuilder.Sql(@"
                DO $$ 
                BEGIN
                    IF NOT EXISTS (
                        SELECT 1 FROM information_schema.columns 
                        WHERE table_name = 'TransformationJobQueue' AND column_name = 'JobId'
                    ) THEN
                        ALTER TABLE ""TransformationJobQueue"" 
                        ADD COLUMN ""JobId"" character varying(50);
                    END IF;
                END $$;
            ");

            // Generate GUIDs for existing rows with NULL JobId
            migrationBuilder.Sql(@"
                UPDATE ""TransformationJobQueue"" 
                SET ""JobId"" = gen_random_uuid()::text 
                WHERE ""JobId"" IS NULL OR ""JobId"" = '';
            ");

            // Make JobId NOT NULL
            migrationBuilder.Sql(@"
                ALTER TABLE ""TransformationJobQueue"" 
                ALTER COLUMN ""JobId"" SET NOT NULL;
            ");

            // Create unique index if it doesn't exist
            migrationBuilder.Sql(@"
                CREATE UNIQUE INDEX IF NOT EXISTS ""IX_TransformationJobQueue_JobId"" 
                ON ""TransformationJobQueue"" (""JobId"");
            ");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_TransformationJobQueue_JobId"";");
            
            migrationBuilder.Sql(@"
                DO $$ 
                BEGIN
                    IF EXISTS (
                        SELECT 1 FROM information_schema.columns 
                        WHERE table_name = 'TransformationJobQueue' AND column_name = 'JobId'
                    ) THEN
                        ALTER TABLE ""TransformationJobQueue"" DROP COLUMN ""JobId"";
                    END IF;
                END $$;
            ");
        }
    }
}
