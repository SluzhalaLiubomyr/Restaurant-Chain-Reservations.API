-- Seed data for the Restaurant Chain Reservations API.
--
-- Plain PostgreSQL for psql (it uses \gset, \if and \echo). Every row is generated inside the database,
-- so nothing passes through the API. Run it against a database the API has already migrated:
--
--   psql -h localhost -U postgres -d reservations_dev -f scripts/seed.sql
--
-- * Idempotent: if any restaurant exists the script prints that it skips and changes nothing.
-- * All or nothing: everything runs in one transaction, so a failure leaves the database untouched.
-- * Repeatable: setseed() fixes the random sequence and parallel query is off, so two runs on empty
--   databases on the same day produce identical rows. Dates are relative to today (Europe/Kyiv):
--   365 days of history and 30 days of upcoming bookings.
-- * Depends on the EF Core schema (snake_case names, enums stored as strings). If the entities change,
--   this script must change with them. No ids are hardcoded: rows look up the parents actually inserted.
-- * Historical rows skip rule 4 (no bookings in the past) on purpose: they are data, not API calls.
--   Every other rule holds: opening hours, seats, the 15-minute buffer, one Closed order per Completed
--   reservation, waiters and dishes from the reservation's restaurant, locked prices and the loyalty discount.

\set ON_ERROR_STOP on
\set QUIET on

BEGIN;

-- Blocks a second seed run started at the same moment until this one finishes; it then sees the rows and skips.
LOCK TABLE restaurants IN SHARE ROW EXCLUSIVE MODE;

SELECT EXISTS (SELECT 1 FROM restaurants) AS seeded \gset
\if :seeded
    \echo 'Seed skipped: the database already has restaurants.'
    ROLLBACK;
    \quit
\endif

\echo 'Seeding...'

-- Parallel workers draw random() in an unpredictable order; one process keeps the sequence repeatable.
SET LOCAL max_parallel_workers_per_gather = 0;
SELECT setseed(0.42) AS setseed_done \gset

-- Word lists ------------------------------------------------------------------------------------------

CREATE TEMP TABLE seed_first_name ON COMMIT DROP AS
SELECT n, v FROM unnest(ARRAY[
    'Oleksandr', 'Andrii', 'Dmytro', 'Serhii', 'Mykola', 'Ivan', 'Taras', 'Bohdan', 'Yurii', 'Maksym',
    'Vasyl', 'Petro', 'Roman', 'Ostap', 'Volodymyr', 'Olena', 'Iryna', 'Nataliia', 'Oksana', 'Tetiana',
    'Mariia', 'Anna', 'Yuliia', 'Kateryna', 'Sofiia', 'Halyna', 'Larysa', 'Viktoriia', 'Solomiia', 'Daryna'
]) WITH ORDINALITY AS x(v, n);

CREATE TEMP TABLE seed_last_name ON COMMIT DROP AS
SELECT n, v FROM unnest(ARRAY[
    'Shevchenko', 'Kovalenko', 'Bondarenko', 'Tkachenko', 'Kravchenko', 'Oliinyk', 'Shevchuk', 'Koval',
    'Polishchuk', 'Bondar', 'Tkachuk', 'Marchenko', 'Lysenko', 'Rudenko', 'Savchenko', 'Petrenko',
    'Klymenko', 'Pavlenko', 'Moroz', 'Melnyk', 'Boiko', 'Kovalchuk', 'Levchenko', 'Karpenko',
    'Ponomarenko', 'Hrytsenko', 'Kuzmenko', 'Vasylenko', 'Ivanenko', 'Didenko'
]) WITH ORDINALITY AS x(v, n);

-- Restaurants: 20 --------------------------------------------------------------------------------------
-- Every restaurant is open at least 10:00-23:00, so the fixed booking slots (12:00 to 21:30) always fit.
-- Close times at or before the open time mean closing after midnight.

INSERT INTO restaurants (name, address, open_time, close_time)
SELECT 'Smak ' || c.city,
       (ARRAY['Khreshchatyk', 'Shevchenka', 'Franka', 'Sobornyi', 'Hrushevskoho'])[1 + floor(random() * 5)::int]
           || ' St, ' || (1 + floor(random() * 120)::int) || ', ' || c.city,
       (ARRAY['08:00', '09:00', '10:00'])[1 + c.n % 3]::time,
       (ARRAY['23:00', '00:00', '01:00', '02:00', '23:30'])[1 + c.n % 5]::time
FROM unnest(ARRAY[
    'Kyiv', 'Lviv', 'Odesa', 'Kharkiv', 'Dnipro', 'Zaporizhzhia', 'Vinnytsia', 'Poltava', 'Chernihiv', 'Sumy',
    'Zhytomyr', 'Rivne', 'Lutsk', 'Ternopil', 'Ivano-Frankivsk', 'Uzhhorod', 'Chernivtsi', 'Khmelnytskyi',
    'Cherkasy', 'Mykolaiv'
]) WITH ORDINALITY AS c(city, n)
ORDER BY c.n;

CREATE TEMP TABLE seed_restaurant ON COMMIT DROP AS
SELECT id, row_number() OVER (ORDER BY id) AS seq FROM restaurants;

-- Tables: 25 per restaurant, numbered 1-25, 2-8 seats ---------------------------------------------------

INSERT INTO tables (restaurant_id, number, seats)
SELECT r.id, t.number, (ARRAY[2, 2, 2, 4, 4, 4, 4, 6, 6, 8])[1 + floor(random() * 10)::int]
FROM seed_restaurant r
CROSS JOIN generate_series(1, 25) AS t(number)
ORDER BY r.seq, t.number;

-- Employees: 10 waiters and 2 managers per restaurant ----------------------------------------------------

INSERT INTO employees (restaurant_id, name, position)
SELECT x.restaurant_id, f.v || ' ' || l.v, x.position
FROM (
    SELECT r.id AS restaurant_id, r.seq, e.n,
           CASE WHEN e.n <= 10 THEN 'Waiter' ELSE 'Manager' END AS position,
           1 + floor(random() * 30)::int AS fi,
           1 + floor(random() * 30)::int AS li
    FROM seed_restaurant r
    CROSS JOIN generate_series(1, 12) AS e(n)
    ORDER BY r.seq, e.n
) x
JOIN seed_first_name f ON f.n = x.fi
JOIN seed_last_name l ON l.n = x.li
ORDER BY x.seq, x.n;

CREATE TEMP TABLE seed_waiter ON COMMIT DROP AS
SELECT restaurant_id, id, row_number() OVER (PARTITION BY restaurant_id ORDER BY id) AS n
FROM employees
WHERE position = 'Waiter';

-- Menu: 40 dishes per restaurant, 8 in each of 5 categories, 50.00-900.00 UAH, about 10% unavailable ----

CREATE TEMP TABLE seed_dish ON COMMIT DROP AS
SELECT d.category, x.name, d.ord * 100 + x.n AS ord, d.lo, d.hi
FROM (VALUES
    (1, 'Salads', 90, 320, ARRAY['Caesar', 'Greek salad', 'Olivier', 'Vinegret', 'Caprese', 'Beetroot salad', 'Warm veal salad', 'Tuna salad']),
    (2, 'Soups', 70, 260, ARRAY['Borscht', 'Chicken broth', 'Mushroom soup', 'Solianka', 'Kapusniak', 'Tomato soup', 'Fish soup', 'Pea soup']),
    (3, 'Mains', 180, 900, ARRAY['Varenyky', 'Holubtsi', 'Chicken Kyiv', 'Deruny', 'Banosh', 'Pork ribs', 'Beef steak', 'Grilled salmon']),
    (4, 'Desserts', 80, 280, ARRAY['Syrnyky', 'Kyiv cake', 'Napoleon', 'Honey cake', 'Cheesecake', 'Apple strudel', 'Pancakes', 'Ice cream']),
    (5, 'Drinks', 50, 400, ARRAY['Uzvar', 'Kompot', 'Kvass', 'Lemonade', 'Espresso', 'Cappuccino', 'Black tea', 'House wine'])
) AS d(ord, category, lo, hi, names)
CROSS JOIN LATERAL unnest(d.names) WITH ORDINALITY AS x(name, n);

INSERT INTO menu_items (restaurant_id, name, category, price, is_available)
SELECT r.id, d.name, d.category,
       (round((d.lo + random() * (d.hi - d.lo))::numeric * 2) / 2)::numeric(12, 2),  -- whole or half hryvnias
       random() >= 0.10
FROM seed_restaurant r
CROSS JOIN seed_dish d
ORDER BY r.seq, d.ord;

-- Customers: 50,000 with unique phones +380 followed by the 9-digit sequence number ---------------------

INSERT INTO customers (name, phone)
SELECT f.v || ' ' || l.v, '+380' || lpad(x.n::text, 9, '0')
FROM (
    SELECT n, 1 + floor(random() * 30)::int AS fi, 1 + floor(random() * 30)::int AS li
    FROM generate_series(1, 50000) AS g(n)
    ORDER BY n
) x
JOIN seed_first_name f ON f.n = x.fi
JOIN seed_last_name l ON l.n = x.li
ORDER BY x.n;

CREATE TEMP TABLE seed_customer ON COMMIT DROP AS
SELECT id, row_number() OVER (ORDER BY id) AS seq FROM customers;
CREATE UNIQUE INDEX ON seed_customer (seq);

ANALYZE restaurants, tables, employees, menu_items, customers;

-- Reservations: exactly 300,000 -------------------------------------------------------------------------
-- Every table has four fixed 2-hour slots a day (12:00, 14:30, 17:00, 19:30). The 30-minute gaps exceed
-- the 15-minute cleaning buffer, so no two seeded bookings can ever conflict. All slots from 365 days ago
-- to 29 days ahead (500 tables x 395 days x 4 = 790,000) are built, and 300,000 are picked at random.

CREATE TEMP TABLE seed_slot ON COMMIT DROP AS
SELECT t.id AS table_id, t.restaurant_id, t.seats, d.day + s.at AS starts_at
FROM tables t
CROSS JOIN generate_series(
    (now() AT TIME ZONE 'Europe/Kyiv')::date - 365,
    (now() AT TIME ZONE 'Europe/Kyiv')::date + 29,
    interval '1 day') AS d(day)
CROSS JOIN unnest(ARRAY[interval '12:00', interval '14:30', interval '17:00', interval '19:30']) AS s(at)
ORDER BY t.id, d.day, s.at;

CREATE TEMP TABLE seed_booking ON COMMIT DROP AS
SELECT p.*, random() AS r_status, random() AS r_guests, random() AS r_regular, random() AS r_customer
FROM (SELECT * FROM seed_slot ORDER BY random() LIMIT 300000) p;

-- About 20% of bookings come from 100 regulars per restaurant, so the loyalty discount (5+ completed visits
-- at the same restaurant) actually shows up; the rest go to any of the 50,000 customers.
-- Bookings that have already ended are about 85% Completed, 10% Cancelled and 5% NoShow;
-- the rest (in progress, later today, upcoming) are Created or Confirmed.
INSERT INTO reservations (restaurant_id, table_id, customer_id, starts_at, duration, guest_count, status)
SELECT b.restaurant_id, b.table_id, c.id, b.starts_at, interval '2 hours',
       1 + floor(b.r_guests * b.seats)::int,
       CASE
           WHEN b.starts_at + interval '2 hours' <= (now() AT TIME ZONE 'Europe/Kyiv') THEN
               CASE WHEN b.r_status < 0.85 THEN 'Completed'
                    WHEN b.r_status < 0.95 THEN 'Cancelled'
                    ELSE 'NoShow' END
           ELSE
               CASE WHEN b.r_status < 0.5 THEN 'Created' ELSE 'Confirmed' END
       END
FROM seed_booking b
JOIN seed_restaurant r ON r.id = b.restaurant_id
JOIN seed_customer c ON c.seq = CASE
    WHEN b.r_regular < 0.20 THEN (r.seq - 1) * 100 + 1 + floor(b.r_customer * 100)::int
    ELSE 1 + floor(b.r_customer * 50000)::int
END
ORDER BY b.starts_at, b.table_id;

ANALYZE reservations;

-- Orders: one Closed order per Completed reservation ----------------------------------------------------
-- Rule 10: the window counts the customer's earlier Completed visits at the same restaurant;
-- 5 or more gives 10%.

CREATE TEMP TABLE seed_order ON COMMIT DROP AS
SELECT v.*, random() AS r_waiter, random() AS r_items, random() AS r_opened, random() AS r_closed
FROM (
    SELECT res.id AS reservation_id, res.restaurant_id, res.starts_at, res.duration,
           CASE WHEN count(*) OVER (
                    PARTITION BY res.customer_id, res.restaurant_id
                    ORDER BY res.starts_at, res.id
                    ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) >= 5
                THEN 10.00 ELSE 0.00 END AS discount_percent
    FROM reservations res
    WHERE res.status = 'Completed'
    ORDER BY res.id
) v;

-- Order items: 2-6 different available dishes from the restaurant's menu, quantity 1-3.
-- Rule 8: the menu price is copied into unit_price.
CREATE TEMP TABLE seed_item ON COMMIT DROP AS
SELECT o.reservation_id, m.id AS menu_item_id, m.price AS unit_price, 1 + floor(random() * 3)::int AS quantity
FROM seed_order o
CROSS JOIN LATERAL (
    SELECT mi.id, mi.price
    FROM menu_items mi
    WHERE mi.restaurant_id = o.restaurant_id AND mi.is_available
    ORDER BY random()
    LIMIT 2 + floor(o.r_items * 5)::int
) m;

-- Totals as the domain computes them: total = subtotal - round(subtotal * discount / 100, 2).
-- PostgreSQL's round(numeric) rounds half away from zero, like Money.Round.
INSERT INTO orders (reservation_id, restaurant_id, waiter_id, status, discount_percent,
                    subtotal, total, created_at, closed_at)
SELECT o.reservation_id, o.restaurant_id, w.id, 'Closed', o.discount_percent,
       s.subtotal,
       s.subtotal - round(s.subtotal * o.discount_percent / 100, 2),
       date_trunc('second', o.starts_at + o.r_opened * interval '10 minutes'),
       date_trunc('second', o.starts_at + interval '75 minutes' + o.r_closed * interval '40 minutes')
FROM seed_order o
JOIN (
    SELECT reservation_id, sum(unit_price * quantity) AS subtotal
    FROM seed_item
    GROUP BY reservation_id
) s ON s.reservation_id = o.reservation_id
JOIN seed_waiter w ON w.restaurant_id = o.restaurant_id AND w.n = 1 + floor(o.r_waiter * 10)::int
ORDER BY o.reservation_id;

INSERT INTO order_items (order_id, menu_item_id, quantity, unit_price)
SELECT ord.id, i.menu_item_id, i.quantity, i.unit_price
FROM seed_item i
JOIN orders ord ON ord.reservation_id = i.reservation_id
ORDER BY ord.id, i.menu_item_id;

-- The domain's Reservation.HasOrder: set for every reservation an order points at.
UPDATE reservations res SET has_order = true
FROM orders ord
WHERE ord.reservation_id = res.id;

-- Checks: any failure raises, so nothing is committed -----------------------------------------------------

DO $$
DECLARE
    bad bigint;
BEGIN
    IF (SELECT count(*) FROM restaurants) <> 20 THEN RAISE EXCEPTION 'expected 20 restaurants'; END IF;
    IF (SELECT count(*) FROM tables) <> 500 THEN RAISE EXCEPTION 'expected 500 tables'; END IF;
    IF (SELECT count(*) FROM customers) <> 50000 THEN RAISE EXCEPTION 'expected 50,000 customers'; END IF;
    IF (SELECT count(*) FROM reservations) <> 300000 THEN RAISE EXCEPTION 'expected 300,000 reservations'; END IF;

    -- Rule 3: no two active bookings of a table within 15 minutes of each other.
    SELECT count(*) INTO bad
    FROM (
        SELECT starts_at,
               lag(starts_at + duration) OVER (PARTITION BY table_id ORDER BY starts_at) AS previous_end
        FROM reservations
        WHERE status IN ('Created', 'Confirmed')
    ) x
    WHERE x.starts_at < x.previous_end + interval '15 minutes';
    IF bad > 0 THEN RAISE EXCEPTION '% active reservations overlap within the 15-minute buffer', bad; END IF;

    -- Exactly one Closed order per Completed reservation, and none for any other status.
    SELECT count(*) INTO bad
    FROM reservations res
    LEFT JOIN orders o ON o.reservation_id = res.id AND o.status = 'Closed'
    WHERE (res.status = 'Completed') <> (o.id IS NOT NULL);
    IF bad > 0 THEN RAISE EXCEPTION '% reservations break the one-Closed-order-per-Completed rule', bad; END IF;

    -- has_order is true exactly for the reservations that have an order.
    SELECT count(*) INTO bad
    FROM reservations res
    WHERE res.has_order <> EXISTS (SELECT 1 FROM orders o WHERE o.reservation_id = res.id);
    IF bad > 0 THEN RAISE EXCEPTION '% reservations have a has_order flag that does not match their orders', bad; END IF;

    -- Every order's total equals its line sum minus the discount, rounded to kopecks.
    SELECT count(*) INTO bad
    FROM orders o
    JOIN (SELECT order_id, sum(unit_price * quantity) AS line_sum FROM order_items GROUP BY order_id) s
        ON s.order_id = o.id
    WHERE o.subtotal <> s.line_sum
       OR o.total <> s.line_sum - round(s.line_sum * o.discount_percent / 100, 2);
    IF bad > 0 THEN RAISE EXCEPTION '% orders have totals that do not match their lines', bad; END IF;
END $$;

COMMIT;

ANALYZE;

\echo 'Seed complete. Row counts:'
\unset QUIET
SELECT c.name AS "table", c.n AS "rows"
FROM (
    SELECT 1, 'restaurants', count(*) FROM restaurants
    UNION ALL SELECT 2, 'tables', count(*) FROM tables
    UNION ALL SELECT 3, 'employees', count(*) FROM employees
    UNION ALL SELECT 4, 'menu_items', count(*) FROM menu_items
    UNION ALL SELECT 5, 'customers', count(*) FROM customers
    UNION ALL SELECT 6, 'reservations', count(*) FROM reservations
    UNION ALL SELECT 7, 'orders', count(*) FROM orders
    UNION ALL SELECT 8, 'order_items', count(*) FROM order_items
) AS c(ord, name, n)
ORDER BY c.ord;

SELECT status, count(*) AS "rows" FROM reservations GROUP BY status ORDER BY status;
