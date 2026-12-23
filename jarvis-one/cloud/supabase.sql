-- Optional private report archive. The browser has no direct table access.
CREATE TABLE IF NOT EXISTS public.jarvis_reports (
    id text PRIMARY KEY,
    report jsonb NOT NULL
);
ALTER TABLE public.jarvis_reports ENABLE ROW LEVEL SECURITY;
REVOKE ALL ON public.jarvis_reports FROM anon, authenticated;
GRANT SELECT, INSERT, UPDATE ON public.jarvis_reports TO service_role;
