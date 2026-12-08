// API origin (the Nginx gateway). EAS profiles set EXPO_PUBLIC_API_URL; the Android emulator reaches the host as 10.0.2.2
export const API_ORIGIN = (process.env.EXPO_PUBLIC_API_URL ?? 'http://10.0.2.2:18000').replace(/\/$/, '');
export const API_BASE = `${API_ORIGIN}/api`;

// Deep links: chotetcongdoan://product/{id} (spec 9) and the web link printed in product QR codes (UC09)
export const SCHEME = 'chotetcongdoan';
