import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  /* config options here */
  allowedDevOrigins: ["192.168.1.80"],
  cacheComponents: true,
  partialPrefetching: true,
};

export default nextConfig;
