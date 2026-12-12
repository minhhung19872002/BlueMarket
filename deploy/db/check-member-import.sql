-- HSMT 3.2.6 (Phase 17 item 41) — after creating / importing member accounts (spec 8, 300.000 accounts):
-- no duplicates, every required field present and well formed, every relation right.
-- Run against the application database: psql "$DATABASE_URL" -f deploy/db/check-member-import.sql
-- Every "problems" value must be 0; the "info" rows are counts for the report.

WITH live_users AS (
    SELECT * FROM iam.users WHERE deleted_at IS NULL
), members AS (
    SELECT m.*, u.id AS account_id, u.phone, u.email, u.full_name, u.status, u.date_of_birth_cipher, u.deleted_at AS user_deleted_at
    FROM iam.member_profiles m
    LEFT JOIN iam.users u ON u.id = m.user_id
    WHERE m.deleted_at IS NULL
), checks(kind, name, value) AS (
    -- Duplicates (the unique indexes should already make these 0)
    SELECT 'problems', 'Trùng số điện thoại', count(*) FROM (SELECT phone FROM live_users WHERE phone IS NOT NULL GROUP BY phone HAVING count(*) > 1) d
    UNION ALL SELECT 'problems', 'Trùng email (không phân biệt hoa thường)', count(*)
        FROM (SELECT lower(email) FROM live_users WHERE email IS NOT NULL GROUP BY lower(email) HAVING count(*) > 1) d
    UNION ALL SELECT 'problems', 'Trùng mã đoàn viên', count(*)
        FROM (SELECT member_code FROM members WHERE member_code IS NOT NULL GROUP BY member_code HAVING count(*) > 1) d
    UNION ALL SELECT 'problems', 'Trùng CCCD (bản băm)', count(*)
        FROM (SELECT id_card_hash FROM members WHERE id_card_hash IS NOT NULL GROUP BY id_card_hash HAVING count(*) > 1) d
    UNION ALL SELECT 'problems', 'Một tài khoản có nhiều hồ sơ đoàn viên', count(*)
        FROM (SELECT user_id FROM members GROUP BY user_id HAVING count(*) > 1) d

    -- Required fields and formats
    UNION ALL SELECT 'problems', 'Thiếu họ tên', count(*) FROM members WHERE coalesce(btrim(full_name), '') = ''
    UNION ALL SELECT 'problems', 'Thiếu số điện thoại', count(*) FROM members WHERE phone IS NULL
    UNION ALL SELECT 'problems', 'SĐT sai định dạng (0 + 9 chữ số)', count(*) FROM members WHERE phone IS NOT NULL AND phone !~ '^0[0-9]{9}$'
    UNION ALL SELECT 'problems', 'Email sai định dạng', count(*)
        FROM members WHERE email IS NOT NULL AND email !~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'
    UNION ALL SELECT 'problems', 'Thiếu đơn vị công đoàn', count(*) FROM members WHERE union_organization_id IS NULL
    UNION ALL SELECT 'problems', 'CCCD có bản băm mà thiếu bản mã (hoặc ngược lại)', count(*)
        FROM members WHERE (id_card_hash IS NULL) <> (id_card_cipher IS NULL)
    UNION ALL SELECT 'problems', 'CCCD lưu dạng rõ (bản "mã" chỉ toàn chữ số)', count(*) FROM members WHERE id_card_cipher ~ '^[0-9]{9,12}$'

    -- Relations
    UNION ALL SELECT 'problems', 'Hồ sơ đoàn viên không có tài khoản', count(*) FROM members WHERE account_id IS NULL
    UNION ALL SELECT 'problems', 'Hồ sơ đoàn viên trỏ tới tài khoản đã xoá', count(*) FROM members WHERE user_deleted_at IS NOT NULL
    UNION ALL SELECT 'problems', 'Đơn vị công đoàn không tồn tại / đã xoá', count(*)
        FROM members m LEFT JOIN iam.union_organizations o ON o.id = m.union_organization_id AND o.deleted_at IS NULL
        WHERE m.union_organization_id IS NOT NULL AND o.id IS NULL
    UNION ALL SELECT 'problems', 'Đơn vị công đoàn không phải cấp cơ sở', count(*)
        FROM members m JOIN iam.union_organizations o ON o.id = m.union_organization_id WHERE o.level <> 'Grassroots'
    UNION ALL SELECT 'problems', 'Công đoàn cơ sở có đoàn viên mà không có đơn vị cấp trên', count(DISTINCT o.id)
        FROM members m JOIN iam.union_organizations o ON o.id = m.union_organization_id
        WHERE o.deleted_at IS NULL AND o.level = 'Grassroots' AND o.parent_id IS NULL
    UNION ALL SELECT 'problems', 'Mã tỉnh / xã không có trong danh mục hành chính', count(*)
        FROM members m
        WHERE (m.province_code IS NOT NULL AND NOT EXISTS (SELECT 1 FROM iam.admin_divisions d WHERE d.code = m.province_code))
           OR (m.ward_code IS NOT NULL AND NOT EXISTS (SELECT 1 FROM iam.admin_divisions d WHERE d.code = m.ward_code))

    -- Counts for the report
    UNION ALL SELECT 'info', 'Hồ sơ đoàn viên', count(*) FROM members
    UNION ALL SELECT 'info', 'Trong đó nhập từ tệp', count(*) FROM members WHERE source = 'Imported'
    UNION ALL SELECT 'info', 'Chờ kích hoạt', count(*) FROM members WHERE status = 'PendingActivation'
    UNION ALL SELECT 'info', 'Có CCCD (mã hoá)', count(*) FROM members WHERE id_card_cipher IS NOT NULL
    UNION ALL SELECT 'info', 'Có ngày sinh (mã hoá)', count(*) FROM members WHERE date_of_birth_cipher IS NOT NULL
    UNION ALL SELECT 'info', 'Đơn vị công đoàn cơ sở có đoàn viên', count(DISTINCT union_organization_id) FROM members
)
SELECT kind, name, value FROM checks ORDER BY kind DESC, value DESC, name;
