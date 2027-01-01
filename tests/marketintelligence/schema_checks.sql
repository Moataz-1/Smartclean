-- All data below is invented, committed production data is never read or changed.
BEGIN;
SET LOCAL search_path = marketintelligence, pg_catalog;
CREATE FUNCTION pg_temp.require(label text, passed boolean) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    IF passed IS DISTINCT FROM true THEN RAISE EXCEPTION 'FAILED: %',label; END IF;
    RAISE NOTICE 'PASS: %',label;
END $$;
CREATE FUNCTION pg_temp.expect_failure(label text, statement text, expected_state text) RETURNS void LANGUAGE plpgsql AS $$
BEGIN
    BEGIN
        EXECUTE statement;
    EXCEPTION WHEN OTHERS THEN
        IF SQLSTATE <> expected_state THEN
            RAISE EXCEPTION 'FAILED: %: expected SQLSTATE %, got %',label,expected_state,SQLSTATE;
        END IF;
        RAISE NOTICE 'PASS: % (SQLSTATE %)',label,expected_state;
        RETURN;
    END;
    RAISE EXCEPTION 'FAILED: %: invalid statement succeeded',label;
END $$;

DO $$
DECLARE
    gif integer; wol integer; syn integer; blocked integer; policy bigint; denied bigint;
    org_a bigint; org_b bigint; site_a bigint; site_a2 bigint; site_b bigint;
    ev_a bigint; ev_b bigint; ev_review bigint; ev_offer bigint;
    lead bigint; score bigint; report bigint; finding bigint; run_id bigint;
BEGIN
    PERFORM pg_temp.require('Gifhorn is first, approved city order',(
        SELECT array_agg(code::text ORDER BY priority)=ARRAY['gifhorn','wolfsburg','braunschweig','hannover'] FROM regions));
    PERFORM pg_temp.require('Restaurants, hotels and oversized contracts excluded',(
        SELECT count(*)=3 AND NOT bool_or(targeted) FROM sectors WHERE code IN ('restaurant','hotel','large_contract')));
    PERFORM pg_temp.require('No live sources enabled by default',(SELECT count(*)=7 AND NOT bool_or(enabled) FROM sources));
    PERFORM pg_temp.require('No live grants; Google blocked',(SELECT count(*)=7 AND NOT bool_or(allow_storage OR allow_external_ai OR allow_automatic_fetch) FROM source_policies)
        AND EXISTS(SELECT 1 FROM source_policies p JOIN sources s ON s.id=p.source_id WHERE s.code='google_places' AND p.decision='blocked'));
    SELECT id INTO gif FROM regions WHERE code='gifhorn';
    SELECT id INTO wol FROM regions WHERE code='wolfsburg';
    SELECT id INTO syn FROM sources WHERE code='synthetic';
    SELECT id INTO blocked FROM sources WHERE code='google_places';
    SELECT id INTO denied FROM source_policies WHERE source_id=blocked;
    PERFORM pg_temp.expect_failure('Duplicate region priority rejected',
      'INSERT INTO regions(code,name,priority) VALUES (''other'',''Andere'',1)','23505');

    -- Reordering is possible atomically and reverted inside the synthetic test.
    SET CONSTRAINTS uq_region_priority DEFERRED;
    UPDATE regions SET priority=3-priority WHERE id IN (gif,wol);
    SET CONSTRAINTS uq_region_priority IMMEDIATE;
    PERFORM pg_temp.require('Priority may be changed without rewriting code',(SELECT priority=1 FROM regions WHERE id=wol));
    SET CONSTRAINTS uq_region_priority DEFERRED;
    UPDATE regions SET priority=3-priority WHERE id IN (gif,wol);
    SET CONSTRAINTS uq_region_priority IMMEDIATE;

    UPDATE sources SET enabled=true WHERE id=syn;
    INSERT INTO source_policies(source_id,version,decision,allow_collection,allow_storage,allow_derived_analysis,
          max_retention_days,permitted_fields,terms_reference,reviewed_at_utc,reviewed_by,valid_until_utc)
      VALUES(syn,2,'approved',true,true,true,30,'["name","city","rating","offer"]','synthetic-fixture',
           now(),'synthetic-test-reviewer',now()+interval '30 days') RETURNING id INTO policy;
    PERFORM pg_temp.expect_failure('Blocked policy cannot grant storage',
      format('INSERT INTO source_policies(source_id, version, decision, allow_collection, allow_storage,max_retention_days,terms_reference) VALUES (%s,2,''blocked'',true,true,30,''fixture'')',blocked),'23514');
    PERFORM pg_temp.expect_failure('Approved policy needs review and validity',
      format('INSERT INTO source_policies(source_id,version,decision,terms_reference) VALUES (%s,3,''approved'',''fixture'')',syn),'23514');
    PERFORM pg_temp.expect_failure('No AI right without derived-analysis right',
      format('INSERT INTO source_policies(source_id,version,decision,allow_external_ai,terms_reference,reviewed_at_utc,reviewed_by,valid_until_utc) VALUES (%s,3,''approved'',true,''fixture'',now(),''synthetic'',now()+interval ''1 day'')',syn),'23514');

    INSERT INTO organizations(name,normalized_name,sector_code) VALUES('Fiktive Firma A','fiktive firma a','office') RETURNING id INTO org_a;
    INSERT INTO organizations(name,normalized_name,sector_code) VALUES('Fiktive Firma B','fiktive firma b','office') RETURNING id INTO org_b;
    INSERT INTO organization_sites(organization_id,region_id,label,city) VALUES(org_a,gif,'Hauptstelle','Gifhorn') RETURNING id INTO site_a;
    INSERT INTO organization_sites(organization_id,region_id,label,city) VALUES(org_a,wol,'Zweigstelle','Wolfsburg') RETURNING id INTO site_a2;
    INSERT INTO organization_sites(organization_id,region_id,label,city) VALUES(org_b,gif,'Hauptstelle','Gifhorn') RETURNING id INTO site_b;
    PERFORM pg_temp.require('One company may have multiple sites',(SELECT count(*)=2 FROM organization_sites WHERE organization_id=org_a));
    INSERT INTO competitors(organization_id) VALUES(org_b);
    PERFORM pg_temp.expect_failure('Competitor identity not duplicated',format('INSERT INTO competitors(organization_id) VALUES(%s)',org_b),'23505');
    PERFORM pg_temp.expect_failure('Verified company without review date rejected',
      format('UPDATE organizations SET verification_state=''verified'' WHERE id=%s',org_a),'23514');

    INSERT INTO source_identities(source_id,external_key,source_policy_id,organization_id,expires_at_utc)
        VALUES(syn,'synthetic-a',policy,org_a,now()+interval '1 day');
    PERFORM pg_temp.expect_failure('External source identity cannot map to second company',
      format('INSERT INTO source_identities(source_id,external_key,source_policy_id,organization_id,expires_at_utc) VALUES(%s,''synthetic-a'',%s,%s,now()+interval ''1 day'')',syn,policy,org_b),'23505');
    PERFORM pg_temp.expect_failure('Blocked source identity storage denied',
      format('INSERT INTO source_identities(source_id,external_key,source_policy_id,organization_id,expires_at_utc) VALUES(%s,''blocked'',%s,%s,now()+interval ''1 day'')',blocked,denied,org_a),'23503');

    INSERT INTO evidence(organization_id,site_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc,status,facts)
      VALUES(org_a,site_a,syn,policy,'business_fact','a-1','fixture-a',now()+interval '1 day','verified','{"city":"Gifhorn"}')
      RETURNING id INTO ev_a;
    INSERT INTO evidence(organization_id,site_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc,status)
      VALUES(org_b,site_b,syn,policy,'business_fact','b-1','fixture-b',now()+interval '1 day','verified') RETURNING id INTO ev_b;
    INSERT INTO field_evidence(organization_id,site_id,evidence_id,field_key) VALUES(org_a,site_a,ev_a,'city');
    PERFORM pg_temp.expect_failure('Cross-company field provenance denied',
      format('INSERT INTO field_evidence(organization_id,site_id,evidence_id,field_key) VALUES(%s,%s,%s,''city'')',org_a,site_a,ev_b),'23503');
    PERFORM pg_temp.expect_failure('Duplicate provenance relation denied',
      format('INSERT INTO field_evidence(organization_id,site_id,evidence_id,field_key) VALUES(%s,%s,%s,''city'')',org_a,site_a,ev_a),'23505');
    PERFORM pg_temp.expect_failure('Cross-company site evidence denied',
      format('INSERT INTO evidence(organization_id,site_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc) VALUES(%s,%s,%s,%s,''business_fact'',''cross'',''fixture'',now()+interval ''1 day'')',org_a,site_b,syn,policy),'23503');
    PERFORM pg_temp.expect_failure('Duplicate source record denied',
      format('INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc) VALUES(%s,%s,%s,''business_fact'',''a-1'',''fixture'',now()+interval ''1 day'')',org_a,syn,policy),'23505');
    PERFORM pg_temp.expect_failure('Blocked review source cannot persist evidence',
      format('INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc) VALUES(%s,%s,%s,''review'',''blocked-review'',''fixture'',now()+interval ''1 day'')',org_a,blocked,denied),'23503');
    PERFORM pg_temp.expect_failure('Incorrect source-policy association denied',
      format('INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc) VALUES(%s,%s,%s,''review'',''wrong-policy'',''fixture'',now()+interval ''1 day'')',org_a,blocked,policy),'23503');
    PERFORM pg_temp.expect_failure('Expired at retrieval evidence denied',
      format('INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc) VALUES(%s,%s,%s,''review'',''bad-expiry'',''fixture'',now())',org_a,syn,policy),'23514');
    PERFORM pg_temp.expect_failure('Non-object evidence rejected',
      format('INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc,facts) VALUES(%s,%s,%s,''review'',''bad-json'',''fixture'',now()+interval ''1 day'',''[]'')',org_a,syn,policy),'23514');

    INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc)
      VALUES(org_b,syn,policy,'review','review-1','synthetic-review',now()+interval '1 day') RETURNING id INTO ev_review;
    INSERT INTO review_signals(id,stars,written) VALUES(ev_review,4,true);
    INSERT INTO review_issues(review_id,category_code) VALUES(ev_review,'quality'),(ev_review,'punctuality');
    PERFORM pg_temp.require('One permitted review can have several categories',(SELECT count(*)=2 FROM review_issues WHERE review_id=ev_review));
    PERFORM pg_temp.expect_failure('Five-star review excluded from negative dataset',format('UPDATE review_signals SET stars=5 WHERE id=%s',ev_review),'23514');
    PERFORM pg_temp.expect_failure('Zero stars rejected',format('UPDATE review_signals SET stars=0 WHERE id=%s',ev_review),'23514');
    PERFORM pg_temp.expect_failure('Business fact cannot masquerade as review',format('INSERT INTO review_signals(id,stars,written) VALUES(%s,3,true)',ev_b),'23503');

    INSERT INTO evidence(organization_id,source_id,source_policy_id,kind,record_key,source_reference,expires_at_utc)
      VALUES(org_b,syn,policy,'offer','offer-1','synthetic-offer',now()+interval '1 day') RETURNING id INTO ev_offer;
    INSERT INTO offer_observations(id,price,currency,tax_basis,price_basis,area_sqm)
      VALUES(ev_offer,150.50,'EUR','net','month',100.00);
    PERFORM pg_temp.require('Money preserved exactly, tax and price period explicit',(
      SELECT price=150.50 AND tax_basis='net' AND price_basis='month' FROM offer_observations WHERE id=ev_offer));
    PERFORM pg_temp.expect_failure('Negative offer price denied',format('UPDATE offer_observations SET price=-1 WHERE id=%s',ev_offer),'23514');
    PERFORM pg_temp.expect_failure('Price with missing tax basis denied',format('UPDATE offer_observations SET tax_basis=NULL WHERE id=%s',ev_offer),'23514');
    PERFORM pg_temp.expect_failure('Price with zero area denied',format('UPDATE offer_observations SET area_sqm=0 WHERE id=%s',ev_offer),'23514');

    INSERT INTO leads(organization_id,site_id) VALUES(org_a,site_a) RETURNING id INTO lead;
    INSERT INTO leads(organization_id,site_id) VALUES(org_a,site_a2);
    PERFORM pg_temp.require('100-company target counts unique businesses, not sites',(
      SELECT count(*)=2 AND count(DISTINCT organization_id)=1 FROM leads WHERE organization_id=org_a));
    PERFORM pg_temp.expect_failure('Duplicate lead per site denied',format('INSERT INTO leads(organization_id,site_id) VALUES(%s,%s)',org_a,site_a),'23505');
    PERFORM pg_temp.expect_failure('Cross-company lead denied',format('INSERT INTO leads(organization_id,site_id) VALUES(%s,%s)',org_a,site_b),'23503');
    PERFORM pg_temp.expect_failure('Unknown lead status denied',format('UPDATE leads SET status=''made_up'' WHERE id=%s',lead),'23514');
    INSERT INTO lead_events(lead_id,event_type,old_status,new_status,actor_user_id) VALUES(lead,'status_changed','new','verified','synthetic-actor');
    UPDATE leads SET status='verified',revision=revision+1,contact_blocked=true WHERE id=lead;
    PERFORM pg_temp.require('Contact block and revision persist',(SELECT contact_blocked AND revision=1 FROM leads WHERE id=lead));
    INSERT INTO lead_scores(lead_id,organization_id,rules_version,industry_fit,geography_fit,evidenced_need,capacity_fit,fresh_evidence,rationale)
      VALUES(lead,org_a,1,25,20,25,15,15,'Synthetische Beispielwertung') RETURNING id INTO score;
    PERFORM pg_temp.require('Five criteria generate exact total 100',(SELECT total=100 FROM lead_scores WHERE id=score));
    PERFORM pg_temp.expect_failure('Overscoring an individual criterion denied',format('UPDATE lead_scores SET industry_fit=26 WHERE id=%s',score),'23514');
    PERFORM pg_temp.expect_failure('Negative scoring denied',format('UPDATE lead_scores SET evidenced_need=-1 WHERE id=%s',score),'23514');
    INSERT INTO score_evidence(score_id,organization_id,evidence_id) VALUES(score,org_a,ev_a);
    PERFORM pg_temp.expect_failure('Score cannot cite another company evidence',
      format('INSERT INTO score_evidence(score_id,organization_id,evidence_id) VALUES(%s,%s,%s)',score,org_a,ev_b),'23503');
    PERFORM pg_temp.expect_failure('Referenced evidence cannot silently disappear',
      format('DELETE FROM evidence WHERE id=%s',ev_a),'23503');

    INSERT INTO collection_runs(source_id,region_id,window_start,window_end) VALUES(syn,gif,'2027-01-04','2027-01-11') RETURNING id INTO run_id;
    PERFORM pg_temp.expect_failure('Duplicate job window denied',
      format('INSERT INTO collection_runs(source_id,region_id,window_start,window_end) VALUES(%s,%s,''2027-01-04'',''2027-01-11'')',syn,gif),'23505');
    PERFORM pg_temp.expect_failure('Collection retry limit denied',format('UPDATE collection_runs SET attempts=6 WHERE id=%s',run_id),'23514');
    PERFORM pg_temp.expect_failure('Running job must have lease',format('UPDATE collection_runs SET status=''running'' WHERE id=%s',run_id),'23514');
    INSERT INTO ai_daily_quotas(provider,quota_date) VALUES('synthetic','2027-01-04');
    PERFORM pg_temp.expect_failure('Default zero external quota rejects reservation',
      'UPDATE ai_daily_quotas SET reserved_requests=1 WHERE provider=''synthetic''','23514');
    UPDATE ai_daily_quotas SET request_limit=1 WHERE provider='synthetic';
    UPDATE ai_daily_quotas SET reserved_requests=reserved_requests+1 WHERE provider='synthetic' AND reserved_requests<request_limit;
    PERFORM pg_temp.require('Atomic bounded reservation admits one request',FOUND);
    UPDATE ai_daily_quotas SET reserved_requests=reserved_requests+1 WHERE provider='synthetic' AND reserved_requests<request_limit;
    PERFORM pg_temp.require('Atomic bounded reservation denies second request',NOT FOUND);
    INSERT INTO ai_runs(provider,quota_date,idempotency_key,model,prompt_version)
        VALUES('synthetic','2027-01-04','00000000-0000-0000-0000-000000000001','mock','v1');
    PERFORM pg_temp.expect_failure('AI call idempotency key cannot be duplicated',
      'INSERT INTO ai_runs(provider,quota_date,idempotency_key,model,prompt_version) VALUES(''synthetic'',''2027-01-04'',''00000000-0000-0000-0000-000000000001'',''mock'',''v1'')','23505');

    INSERT INTO findings(region_id,kind,summary,sample_size) VALUES(gif,'market_observation','Synthetischer Befund',1) RETURNING id INTO finding;
    INSERT INTO finding_evidence(finding_id,evidence_id) VALUES(finding,ev_review);
    INSERT INTO reports(region_id,period_type,period_start,period_end) VALUES(gif,'weekly','2027-01-04','2027-01-11') RETURNING id INTO report;
    INSERT INTO report_findings(report_id,finding_id) VALUES(report,finding);
    INSERT INTO reports(period_type,period_start,period_end) VALUES('monthly','2027-01-01','2027-02-01');
    PERFORM pg_temp.expect_failure('Global report with null region not duplicated',
      'INSERT INTO reports(period_type,period_start,period_end) VALUES(''monthly'',''2027-01-01'',''2027-02-01'')','23505');
    PERFORM pg_temp.expect_failure('Incorrect weekly boundary denied',
      'INSERT INTO reports(period_type,period_start,period_end) VALUES(''weekly'',''2027-01-05'',''2027-01-12'')','23514');
    PERFORM pg_temp.require('Important query and cleanup indexes exist',(
      SELECT count(*)=7 FROM pg_indexes WHERE schemaname='marketintelligence' AND indexname IN
        ('ix_org_name','ix_sites_region_org','ix_evidence_expiry','ix_leads_status','ix_lead_scores_latest','ix_collection_claim','ix_reports_period')));
END $$;
ROLLBACK;

DO $$
BEGIN
    IF (SELECT count(*) FROM marketintelligence.organizations) <> 0 OR
       (SELECT count(*) FROM marketintelligence.regions) <> 4 THEN
        RAISE EXCEPTION 'Fixture rollback failed';
    END IF;
    RAISE NOTICE 'PASS: test fixtures rolled back, regions remain';
END $$;
