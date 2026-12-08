import { useEffect } from 'react';
import { useLocation } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { marketingApi } from '../api/marketing';

// UC63: a link from a CRM campaign carries ?cmp=<campaign id>; a signed-in buyer opening it counts as one click
const CampaignClickTracker = () => {
  const { search } = useLocation();
  const { isLoggedIn } = useAuth();
  const campaignId = new URLSearchParams(search).get('cmp');
  useEffect(() => {
    if (!isLoggedIn || !campaignId || !/^[0-9a-f-]{36}$/i.test(campaignId)) return;
    marketingApi.campaignClick(campaignId).catch(() => undefined);
  }, [isLoggedIn, campaignId]);
  return null;
};

export default CampaignClickTracker;
