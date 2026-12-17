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
        const url = error.config?.url ?? '';
        const isAuthRequest = url.includes('/auth/login') || url.includes('/auth/register');

        if (error.response?.status === 401 && !isAuthRequest && !error.config?.skipAuthRedirect) {
            storage.remove('token');
            storage.remove('user');
            // Token je istekao ili više ne važi (npr. promijenjena uloga): prijava pokazuje objašnjenje.
            window.location.href = '/login?sesija=istekla';
        }
        return Promise.reject(error);
    }
);

export default api;