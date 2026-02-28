import { createBrowserRouter, Navigate } from "react-router";
import App from "../layout/App";
import HomePage from "../../features/home/HomePage";
import PostDashboard from "../../features/posts/dashboard/PostDashboard";
import PostForm from "../../features/posts/form/PostForm";
import PostDetailPage from "../../features/posts/details/PostDetailPage";
import TestErrors from "../../features/errors/TestErrors";
import NotFound from "../../features/errors/NotFound";
import ServerError from "../../features/errors/ServerError";
import LoginForm from "../../features/account/LoginForm";
import RequireAuth from "./RequireAuth";
import RegisterForm from "../../features/account/RegisterForm";
import ProfilePage from "../../features/profiles/ProfilePage";

export const router = createBrowserRouter([
    {
        path: '/',
        element: <App />,
        children: [
            {element: <RequireAuth />, children: [
                { path: 'posts', element: <PostDashboard /> },
                { path: 'posts/:id', element: <PostDetailPage /> },
                { path: 'create-post', element: <PostForm key='create' /> },
                { path: 'manage/:id', element: <PostForm /> },
                { path: 'profiles/:id', element: <ProfilePage /> },
            ]},
            { path: '', element: <HomePage /> },
            { path: 'errors', element: <TestErrors /> },
            { path: 'not-found', element: <NotFound /> },
            { path: 'server-error', element: <ServerError /> },
            { path: 'login', element: <LoginForm /> },
            { path: 'register', element: <RegisterForm /> },
            { path: '*', element: <Navigate replace to='/not-found' /> },
        ]
    }
])