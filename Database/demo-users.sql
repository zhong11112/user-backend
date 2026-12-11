INSERT INTO public.directory_users (login, display_name, is_admin, is_active)
SELECT login, display_name, is_admin, is_active
FROM (VALUES
    ('demo-admin', '示例管理员', true, true),
    ('demo-user-01', '示例用户一', false, true),
    ('demo-user-02', '示例用户二', false, true),
    ('demo-user-03', '示例用户三', false, true),
    ('demo-user-04', '示例用户四', false, true),
    ('demo-user-05', '示例用户五', false, false)
) AS demo(login, display_name, is_admin, is_active)
WHERE NOT EXISTS (SELECT 1 FROM public.directory_users)
ON CONFLICT (login) DO NOTHING;
