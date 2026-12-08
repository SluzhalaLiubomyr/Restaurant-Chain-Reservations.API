#!/bin/sh
# Runs seed.sql once the schema exists. Used by the `seed` compose service (postgres image, psql client);
# connection settings come from the standard PGHOST / PGPORT / PGUSER / PGPASSWORD / PGDATABASE variables.
#
# Fake data never goes into Production. Other environments are seeded only in Development,
# unless SEED_DATABASE=true (seed) or SEED_DATABASE=false (skip) says otherwise.
set -eu

script_dir=$(dirname "$0")
app_env=${APP_ENV:-Development}
seed=${SEED_DATABASE:-}

if [ "$app_env" = "Production" ]; then
    echo "Seed skipped: APP_ENV is Production."
    exit 0
fi
if [ "$seed" = "false" ] || { [ -z "$seed" ] && [ "$app_env" != "Development" ]; }; then
    echo "Seed skipped: APP_ENV is $app_env (set SEED_DATABASE=true to seed it)."
    exit 0
fi

# order_items is created by the last table-creating migration; compose already waits for the migrate
# service, so this loop matters only when the script is run on its own.
echo "Waiting for the schema..."
tries=0
until [ "$(psql -tAq -c "SELECT to_regclass('public.order_items') IS NOT NULL" 2>/dev/null)" = "t" ]; do
    tries=$((tries + 1))
    if [ "$tries" -ge 90 ]; then
        echo "The schema did not appear within 3 minutes; has the API applied its migrations?" >&2
        exit 1
    fi
    sleep 2
done

exec psql -v ON_ERROR_STOP=1 -f "$script_dir/seed.sql"
