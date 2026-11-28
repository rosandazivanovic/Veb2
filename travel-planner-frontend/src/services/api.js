import axios from 'axios';
import { storage } from './storage';

const api = axios.create({
    baseURL: import.meta.env.VITE_API_URL,
    headers: { 'Content-Type': 'application/json' }
});

api.interceptors.request.use(config => {
    const token = storage.get('token');
    if (token) config.headers.Authorization = `Bearer ${token}`;
    return config;
});

api.interceptors.response.use(
    response => response,
    error => {
        // 401 na login/register znači pogrešne podatke, ne istekao token.
        // Tu ne smijemo preusmjeravati, inače se stranica ponovo učita i poruka o grešci nestane.
        const url = error.config?.url ?? '';
        const isAuthRequest = url.includes('/auth/login') || url.includes('/auth/register');

        if (error.response?.status === 401 && !isAuthRequest && !error.config?.skipAuthRedirect) {
            storage.remove('token');
            storage.remove('user');
            window.location.href = '/login';
        }
        return Promise.reject(error);
    }
);

export default api;