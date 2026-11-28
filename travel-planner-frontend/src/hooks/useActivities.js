import { useState, useEffect } from 'react';
import activityService from '../services/activityService';
import { getErrorMessage } from '../utils/apiError';

export function useActivities(planId) {
    const [activities, setActivities] = useState([]);
    const [loading, setLoading] = useState(true);
    const [error, setError] = useState('');

    useEffect(() => {
        activityService.getAll(planId)
            .then(res => setActivities(res.data))
            .catch(err => setError(getErrorMessage(err, 'Greška pri učitavanju aktivnosti')))
            .finally(() => setLoading(false));
    }, [planId]);

    const addActivity = async (data) => {
        const res = await activityService.create(planId, data);
        setActivities(prev => [...prev, res.data]);
        return res.data;
    };

    const updateActivity = async (id, data) => {
        const res = await activityService.update(planId, id, data);
        setActivities(prev => prev.map(a => a.id === id ? res.data : a));
        return res.data;
    };

    const deleteActivity = async (id) => {
        await activityService.delete(planId, id);
        setActivities(prev => prev.filter(a => a.id !== id));
    };

    return { activities, loading,error, addActivity, updateActivity, deleteActivity };
}