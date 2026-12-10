import api from './api';

const userService = {
    getAll: () => api.get('/users'),
    updateRole: (id, role) => api.put(`/users/${id}/role`, { role }),
    delete: (id) => api.delete(`/users/${id}`),
};

export default userService;