-- Runs once on an empty data volume. btree_gist is needed by the exclusion constraint
-- that forbids overlapping bookings (court_id WITH =, period WITH &&).
CREATE EXTENSION IF NOT EXISTS btree_gist;

-- Also in template1, so databases created from it (the throwaway test databases) have it.
\connect template1
CREATE EXTENSION IF NOT EXISTS btree_gist;
