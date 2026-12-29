using Gymvoryn.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Gymvoryn.Infrastructure.Migrations.Local;

[DbContext(typeof(LocalDbContext))]
[Migration("20270102010002_LocalMemberFinance")]
public sealed class LocalMemberFinance : Migration
{
    protected override void Up(MigrationBuilder migration) => migration.Sql("""
        ALTER TABLE public.membership_events ADD UNIQUE(tenant,branch,member,operation);
        CREATE TABLE public.member_finance(
          tenant uuid NOT NULL,branch uuid NOT NULL,operation uuid NOT NULL,
          revision bigint  NOT NULL,
          member uuid NOT NULL, version integer NOT NULL CHECK(version>0),
          period uuid, source uuid, reference text, business_day date NOT NULL,
          currency text NOT NULL CHECK(currency ~ '^[A-Z]{3}$'),amount numeric(12,2) NOT NULL CHECK(amount>=0),
          data jsonb NOT NULL,PRIMARY KEY(tenant,operation), UNIQUE(tenant,revision), UNIQUE(tenant,member,version),
          UNIQUE(tenant,period), UNIQUE(tenant,reference), UNIQUE(tenant,branch,member,currency,operation),
          CHECK(data->'command'->>'action' IN ('invoice','payment','verify','verifyAdvance','reject','allocate','refund','reverse','credit')),
          CHECK((data->'command'->>'amount')::numeric IS NOT DISTINCT FROM amount),
          CHECK(data->'command'->>'action' IS NOT NULL AND (data->>'tenant')::uuid IS NOT DISTINCT FROM tenant
            AND (data->>'version')::integer IS NOT DISTINCT FROM version
            AND (data->>'day')::date IS NOT DISTINCT FROM business_day
            AND (data->>'period')::uuid IS NOT DISTINCT FROM period
            AND (data->'command'->>'source')::uuid IS NOT DISTINCT FROM source
            AND (data->'command'->>'reference') IS NOT DISTINCT FROM reference
            AND (data->'command'->>'branch')::uuid IS NOT DISTINCT FROM branch
            AND (data->'command'->>'operation')::uuid IS NOT DISTINCT FROM operation
            AND (data->'command'->>'member')::uuid IS NOT DISTINCT FROM member
            AND data->'command'->>'currency' IS NOT DISTINCT FROM currency),
          FOREIGN KEY(tenant,branch,member) REFERENCES public.members(tenant,branch,id),
          FOREIGN KEY(tenant,branch,member,period) REFERENCES public.membership_events(tenant,branch,member,operation),
          FOREIGN KEY(tenant,branch,member,currency,source) REFERENCES public.member_finance(tenant,branch,member,currency,operation));
        CREATE FUNCTION public.check_member_journal() RETURNS trigger
        LANGUAGE plpgsql SET search_path=pg_catalog AS $$
        DECLARE debits numeric; credits numeric; allocated numeric; item jsonb;
        BEGIN
          IF jsonb_typeof(NEW.data->'journal') IS DISTINCT FROM 'array' THEN
            RAISE EXCEPTION 'Invalid journal' USING ERRCODE='23514';
          END IF;
          SELECT COALESCE(sum(debit),0),COALESCE(sum(credit),0) INTO debits,credits
          FROM jsonb_to_recordset(NEW.data->'journal') AS j(debit numeric,credit numeric);
          IF debits<>credits OR EXISTS (
            SELECT FROM jsonb_to_recordset(NEW.data->'journal') AS j(debit numeric,credit numeric)
            WHERE debit IS NULL OR credit IS NULL OR debit<0 OR credit<0 OR (debit>0)=(credit>0)
               OR debit<>round(debit,2) OR credit<>round(credit,2))
            OR (debits<>NEW.amount AND NOT (NEW.data->'command'->>'action'='payment' AND debits=0)) THEN
            RAISE EXCEPTION 'Invalid journal totals' USING ERRCODE='23514';
          END IF;
          allocated:=0;
          FOR item IN SELECT value FROM jsonb_array_elements(NULLIF(NEW.data->'command'->'allocations','null'::jsonb))
          LOOP
            IF (item->>'amount') IS NULL OR (item->>'amount')::numeric<=0
              OR (item->>'amount')::numeric<>round((item->>'amount')::numeric,2)
              OR NOT EXISTS(SELECT FROM public.member_finance f WHERE f.tenant=NEW.tenant AND f.branch=NEW.branch
                AND f.member=NEW.member AND f.currency=NEW.currency AND f.operation=(item->>'invoice')::uuid
                AND f.data->'command'->>'action'='invoice') THEN
              RAISE EXCEPTION 'Invalid allocation' USING ERRCODE='23514';
            END IF;
            allocated:=allocated+(item->>'amount')::numeric;
          END LOOP;
          IF allocated>NEW.amount THEN RAISE EXCEPTION 'Allocation total' USING ERRCODE='23514'; END IF;
          RETURN NEW;
        END $$;
        CREATE TRIGGER validate_member_journal BEFORE INSERT ON public.member_finance
          FOR EACH ROW EXECUTE FUNCTION public.check_member_journal();
        CREATE INDEX finance_date ON public.member_finance(tenant,branch,business_day);
        CREATE UNIQUE INDEX finance_decision ON public.member_finance(tenant,source)
          WHERE data->'command'->>'action' IN ('verify','verifyAdvance','reject');
        ALTER TABLE public.member_finance ENABLE ROW LEVEL SECURITY;
        ALTER TABLE public.member_finance FORCE ROW LEVEL SECURITY;
        CREATE POLICY tenant_scope ON public.member_finance TO gym_local
          USING (tenant=nullif(current_setting('gym.tenant_id',true),'')::uuid AND tenant=(SELECT tenant_id FROM public.local_binding) AND branch=(SELECT i."BranchId" FROM public."Installations" i JOIN public.local_binding l ON l.installation_id=i."Id" AND l.tenant_id=i."TenantId"));
        GRANT SELECT,INSERT ON public.member_finance TO gym_local;
        """);
    protected override void Down(MigrationBuilder migration) => throw new NotSupportedException("Preserve financial history.");
}
