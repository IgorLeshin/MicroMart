import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter, Link, Route, Routes } from 'react-router-dom';
import { AdminNavLink } from './features/admin/AdminNavLink';
import { AdminProductFormPage } from './features/admin/AdminProductFormPage';
import { AdminProductsPage } from './features/admin/AdminProductsPage';
import { DevToolsPage } from './features/admin/devtools/DevToolsPage';
import { AdminOrderPage } from './features/admin/orders/AdminOrderPage';
import { AdminOrdersPage } from './features/admin/orders/AdminOrdersPage';
import { RequireAdmin } from './features/admin/RequireAdmin';
import { AuthNav } from './features/auth/AuthNav';
import { BasketNavLink } from './features/basket/BasketNavLink';
import { BasketPage } from './features/basket/BasketPage';
import { MyOrdersPage } from './features/orders/MyOrdersPage';
import { OrderPage } from './features/orders/OrderPage';
import { OrdersNavLink } from './features/orders/OrdersNavLink';
import { CatalogPage } from './features/catalog/CatalogPage';
import { ProductDetailPage } from './features/product/ProductDetailPage';

const queryClient = new QueryClient();

function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <BrowserRouter>
        <header className="border-b border-slate-200 bg-white">
          <div className="mx-auto flex max-w-5xl items-center justify-between px-4 py-3">
            <Link to="/" className="text-lg font-semibold text-slate-900">
              MicroMart
            </Link>
            <div className="flex items-center gap-4">
              <BasketNavLink />
              <OrdersNavLink />
              <AdminNavLink />
              <AuthNav />
            </div>
          </div>
        </header>
        <Routes>
          <Route path="/" element={<CatalogPage />} />
          <Route path="/products/:id" element={<ProductDetailPage />} />
          <Route path="/basket" element={<BasketPage />} />
          <Route path="/orders" element={<MyOrdersPage />} />
          <Route path="/orders/:id" element={<OrderPage />} />
          <Route
            path="/admin/products"
            element={
              <RequireAdmin>
                <AdminProductsPage />
              </RequireAdmin>
            }
          />
          <Route
            path="/admin/products/new"
            element={
              <RequireAdmin>
                <AdminProductFormPage />
              </RequireAdmin>
            }
          />
          <Route
            path="/admin/products/:id/edit"
            element={
              <RequireAdmin>
                <AdminProductFormPage />
              </RequireAdmin>
            }
          />
          <Route
            path="/admin/orders"
            element={
              <RequireAdmin>
                <AdminOrdersPage />
              </RequireAdmin>
            }
          />
          <Route
            path="/admin/orders/:id"
            element={
              <RequireAdmin>
                <AdminOrderPage />
              </RequireAdmin>
            }
          />
          <Route
            path="/admin/dev-tools"
            element={
              <RequireAdmin>
                <DevToolsPage />
              </RequireAdmin>
            }
          />
        </Routes>
      </BrowserRouter>
    </QueryClientProvider>
  );
}

export default App;
