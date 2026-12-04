using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Reservations.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Rule 3 backstop: enables btree_gist and adds an exclusion constraint so that no two active
    /// (Created / Confirmed) reservations of one table have overlapping [start, end + 15 min) ranges.
    /// Two such ranges overlap exactly when each reservation starts before the other's end plus 15 minutes,
    /// the same test the domain applies. Cancelled, NoShow and Completed rows are ignored.
    /// </summary>
    public partial class ReservationNoOverlap : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:PostgresExtension:btree_gist", ",,");

            // Databases created before this rule existed may already hold overlapping active bookings,
            // which would make ADD CONSTRAINT fail. Resolve them first: per table, walk the active rows
            // in id order (first booked wins), keep a row if it clears every row kept so far, and cancel it otherwise.
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    r record;
                BEGIN
                    CREATE TEMP TABLE kept_reservations (
                        table_id integer NOT NULL,
                        slot tsrange NOT NULL
                    ) ON COMMIT DROP;

                    FOR r IN
                        SELECT id, table_id,
                               tsrange(starts_at, starts_at + duration + interval '15 minutes', '[)') AS slot
                        FROM reservations
                        WHERE status IN ('Created', 'Confirmed')
                        ORDER BY id
                    LOOP
                        IF EXISTS (
                            SELECT 1 FROM kept_reservations k
                            WHERE k.table_id = r.table_id AND k.slot && r.slot
                        ) THEN
                            UPDATE reservations SET status = 'Cancelled' WHERE id = r.id;
                            RAISE NOTICE 'Cancelled reservation % (overlaps an earlier active booking on table %)', r.id, r.table_id;
                        ELSE
                            INSERT INTO kept_reservations VALUES (r.table_id, r.slot);
                        END IF;
                    END LOOP;

                    DROP TABLE kept_reservations;
                END $$;
                """);

            migrationBuilder.Sql("""
                ALTER TABLE reservations
                    ADD CONSTRAINT ex_reservations_table_id_no_overlap
                    EXCLUDE USING gist (
                        table_id WITH =,
                        tsrange(starts_at, starts_at + duration + interval '15 minutes', '[)') WITH &&
                    )
                    WHERE (status IN ('Created', 'Confirmed'));
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE reservations DROP CONSTRAINT ex_reservations_table_id_no_overlap;");

            migrationBuilder.AlterDatabase()
                .OldAnnotation("Npgsql:PostgresExtension:btree_gist", ",,");
        }
    }
}
