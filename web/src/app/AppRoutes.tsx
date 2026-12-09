import { Route, Routes } from 'react-router';
import { AppLayout } from './AppLayout';
import { RestaurantPickerPage } from '../features/restaurants/RestaurantPickerPage';
import { DayViewPage } from '../features/day-view/DayViewPage';
import { ReservationCardPage } from '../features/reservation-card/ReservationCardPage';
import { NewReservationPage } from '../features/new-reservation/NewReservationPage';
import { NotFoundPage } from './NotFoundPage';

export function AppRoutes() {
  return (
    <Routes>
      <Route element={<AppLayout />}>
        <Route index element={<RestaurantPickerPage />} />
        <Route path="restaurants/:restaurantId/day" element={<DayViewPage />} />
        <Route path="restaurants/:restaurantId/reservations/new" element={<NewReservationPage />} />
        <Route path="reservations/:reservationId" element={<ReservationCardPage />} />
        <Route path="*" element={<NotFoundPage />} />
      </Route>
    </Routes>
  );
}
