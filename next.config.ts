import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  /* config options here */
  allowedDevOrigins: ["192.168.1.80"],
  cacheComponents: true,
  partialPrefetching: true,
  output: process.env.QUZZLER_STANDALONE === "true" ? "standalone" : undefined,
};

export default nextConfig;
